using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VssttMod;

// The only client request is for metadata. Execution stays on the game's
// normal command path, including the server's own privilege checks.
[ProtoContract]
internal sealed class CommandRequest { }

[ProtoContract]
internal sealed class CommandSnapshot
{
    [ProtoMember(1)] public CommandEntry[] Entries { get; set; } = [];
    [ProtoMember(2)] public string Role { get; set; } = "";
}

internal enum CommandAccess { Player, Admin, Custom }

[ProtoContract]
internal sealed class CommandEntry
{
    [ProtoMember(1)] public string Path { get; set; } = "";
    [ProtoMember(2)] public string Syntax { get; set; } = "";
    [ProtoMember(3)] public string Description { get; set; } = "";
    [ProtoMember(4)] public string Aliases { get; set; } = "";
    [ProtoMember(5)] public string Required { get; set; } = "";
    [ProtoMember(6)] public bool Allowed { get; set; }
    [ProtoMember(7)] public CommandAccess Access { get; set; }
    [ProtoMember(8)] public string Roles { get; set; } = "";

    internal bool Matches(string query) => new[] { Path, Syntax, Description, Aliases, Required, Roles }
        .Any(s => s.Contains(query, StringComparison.OrdinalIgnoreCase));
}

internal static class CommandIndex
{
    // Only known read-only queries have a Run button. Never execute syntax,
    // descriptions or arbitrary text received over the network.
    internal static readonly Dictionary<string,string> Queries = new()
    {
        [".help"] = "client", ["/help"] = "server", [".time"] = "time",
        [".clients"] = "players", ["/land info"] = "land", ["/land list"] = "claims",
        ["/vsscsmod cluster info"] = "cluster"
    };

    private static readonly HashSet<string> Native = new(Privilege.AllCodes(), StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> PlayerPrivileges =
    [
        Privilege.chat, Privilege.buildblocks, Privilege.useblock, Privilege.attackplayers,
        Privilege.attackcreatures, Privilege.claimland, Privilege.selfkill,
        Privilege.controlplayergroups, Privilege.manageplayergroups
    ];

    private static bool Grants(IPlayerRole role, string code) =>
        role.Privileges.Contains(code) || role.RuntimePrivileges?.Contains(code) == true;

    internal static CommandEntry[] Read(IChatCommandApi? commands, IPlayer? player, bool server,
        IServerConfig? config = null, bool civilization = false, ILogger? logger = null) =>
        commands == null || player == null ? [] :
            Read(commands, new Caller { Player = player }, server, config, civilization, logger);

    internal static CommandEntry[] Read(IChatCommandApi commands, Caller caller, bool server,
        IServerConfig? config, bool civilization, ILogger? logger = null)
    {
        var result = new Dictionary<string,CommandEntry>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<IChatCommand>(ReferenceEqualityComparer.Instance);
        var roles = config?.Roles ?? [];
        var standard = roles.FirstOrDefault(r => r.Code == config?.DefaultRoleCode);
        string prefix = server ? "/" : ".";

        void Add(string path, string syntax, string description, string aliases, string privilege, bool available)
        {
            bool ordinary = privilege.Length == 0 || (standard != null && !standard.Privileges.Contains("*")
                ? Grants(standard, privilege) : PlayerPrivileges.Contains(privilege));
            var access = privilege.Length != 0 && !Native.Contains(privilege) ? CommandAccess.Custom :
                ordinary ? CommandAccess.Player : CommandAccess.Admin;
            result[path] = new CommandEntry
            {
                Path = path, Syntax = syntax.Trim(), Description = description, Aliases = aliases,
                Required = privilege, Allowed = available, Access = access,
                Roles = string.Join(", ", roles.Where(r => Grants(r, privilege)).Select(r => r.Code))
            };
        }

        void Visit(IChatCommand cmd, string parent)
        {
            if (!visited.Add(cmd)) return;
            string path = parent + cmd.Name;
            string required = "";
            bool allowed = false;
            string syntax = path;
            try
            {
                // 1.22 exposes inherited GetPrivilege on the implementation only.
                required = cmd.GetType().GetMethod("GetPrivilege", Type.EmptyTypes)?.Invoke(cmd, null) as string ?? "";
                allowed = !server && required.Length == 0 || cmd.IsAvailableTo(caller);
                syntax = cmd.CallSyntaxUnformatted ?? path;
            }
            catch (Exception ex) { logger?.Debug("[vssttmod] Command {0}: {1}", path, ex.Message); }
            var aliases = (cmd.Aliases ?? []).Select(s => parent + s)
                .Concat((cmd.RootAliases ?? []).Select(s => prefix + s)).Distinct();
            Add(path, syntax, cmd.Description ?? "", string.Join(", ", aliases), required, allowed);
            foreach (var child in cmd.Subcommands ?? []) Visit(child, path + " ");
        }

        // A root alias can refer to a nested command. Traverse its real parent first.
        foreach (var pair in commands)
            if (pair.Key.Equals(pair.Value.Name, StringComparison.OrdinalIgnoreCase)) Visit(pair.Value, prefix);
        foreach (var pair in commands)
            if (!visited.Contains(pair.Value)) Visit(pair.Value, prefix);

        // Civilization Simulation parses OptionalAll itself and registers no children.
        if (server && civilization && result.ContainsKey("/vsscsmod"))
        {
            result.Remove("/vscncs");
            void Civilization(string name, string args = "", bool admin = true)
            {
                string suffix = name.Length == 0 ? "" : " " + name;
                string path = "/vsscsmod" + suffix;
                string permission = admin ? Privilege.controlserver : Privilege.chat;
                Add(path, path + " " + args, "Seraph Civilization Simulation", "/vscncs" + suffix,
                    permission, caller.HasPrivilege(Privilege.chat) && caller.HasPrivilege(permission));
            }
            Civilization("");
            Civilization("cluster info", admin: false);
            Civilization("statuscopy", admin: false);
            foreach (string name in new[] { "reload config", "resetall", "reset stop", "territory debug", "tribe list",
                "cluster list", "cluster infoall", "cluster resetall", "cluster reroll" }) Civilization(name);
            Civilization("reload content", "[all|announcements|tutorials]");
            Civilization("reset", "<player>");
            Civilization("reset start", "<count>");
            Civilization("name reset", "<name|uid>");
            Civilization("tribe delete", "<tribe>");
            Civilization("cluster who", "<player>");
            Civilization("cluster tp", "<index>");
            Civilization("cluster assign", "<player> <friend>");
            Civilization("cluster reset", "<player>");
            foreach (string mode in new[] { "on", "off", "toggle", "status" })
            {
                Civilization("sleep " + mode);
                Civilization("tribe solo " + mode);
            }
            foreach (string kind in new[] { "announcements", "tutorials" })
            {
                string part = "content " + kind + " ";
                Civilization(part + "list");
                Civilization(part + "add", "<title> | <HTML>");
                Civilization(part + "edit", "<id> <title> | <HTML>");
                Civilization(part + "delete", "<id>");
                Civilization(part + "clear");
            }
        }
        return result.Values.ToArray();
    }
}
