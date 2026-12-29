namespace VssttMod;

internal readonly record struct NodePosition(int Column, double Row);

internal sealed class TreeLayout
{
    public Dictionary<string, NodePosition> Positions { get; } = [];
    public int Columns { get; }
    public int Rows { get; }

    public TreeLayout(Chapter chapter)
    {
        var local = chapter.Cards.ToDictionary(c => c.Id);
        var children = chapter.Cards.Where(c => local.ContainsKey(c.Parent)).ToLookup(c => c.Parent);
        var roots = chapter.Cards.Where(c => !local.ContainsKey(c.Parent)).ToArray();
        int Size(TechnologyNode card) => 1 + children[card.Id].Sum(Size);
        int row = 0;
        double Visit(TechnologyNode card, int depth)
        {
            var branch = children[card.Id].OrderByDescending(Size).ToArray();
            double r;
            if (branch.Length == 0) r = row++;
            else
            {
                var first = Visit(branch[0], depth + 1);
                var last = first;
                foreach (var child in branch.Skip(1)) last = Visit(child, depth + 1);
                // Keep the first child near its parent even for very wide branches.
                r = first + Math.Min(.75, (last - first) / 2);
            }
            Positions.Add(card.Id, new(depth, r));
            return r;
        }
        foreach (var root in roots) Visit(root, 0);
        Columns = Positions.Values.Select(p => p.Column).DefaultIfEmpty(0).Max() + 1;
        Rows = row;
    }
}
