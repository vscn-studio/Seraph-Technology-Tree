using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VssttMod;

// One local scene per visible step. Nothing is placed in the client's world.
internal sealed class QuestPreview(ICoreClientAPI client, ElementBounds bounds, QuestItems items, string id,
    QuestBlueprint.Plan? plan, int step, float yaw, float pitch) : GuiElement(client, bounds)
{
    private readonly List<(MultiTextureMeshRef Mesh, QuestBlueprint.Part Part)> meshes = [];
    public bool Paused { get; set; }
    public float Angle { get; set; }
    private readonly Matrixf scene = new(), model = new(), view = new();
    private readonly Vec3f center = new();
    private readonly QuestParticles particles = new(client);
    private float radius;
    private bool initialized;
    public bool HasStructure => plan != null && (!initialized || meshes.Count > 0);
    public float Yaw { get; set; } = yaw;
    public float Pitch { get; set; } = pitch;

    public override void ComposeElements(Cairo.Context ctx, Cairo.ImageSurface surface) => Bounds.CalcWorldBounds();

    // Generic containers use one shape with different textures for each wood type.
    private sealed class ContainerTextures(ITexPositionSource textures, string prefix) : ITexPositionSource
    {
        public TextureAtlasPosition? this[string key] => textures[prefix + key];
        public Size2i? AtlasSize => textures.AtlasSize;
    }

    private sealed class MechanicalTextures(ICoreClientAPI api, ITexPositionSource textures) : ITexPositionSource
    {
        public TextureAtlasPosition? this[string key] => key switch
        {
            "metal" => api.BlockTextureAtlas[new AssetLocation("game:block/metal/sheet-plain/iron2")],
            "wood" => api.BlockTextureAtlas[new AssetLocation("game:block/wood/planks/generic")],
            _ => textures[key]
        };
        public Size2i? AtlasSize => textures.AtlasSize;
    }

    private MeshData? Build(Block block, QuestBlueprint.Part part)
    {
        if (part.Shape != null)
        {
            var shape = Shape.TryGet(api, new AssetLocation(part.Shape));
            if (shape == null) return null;
            var textures = api.Tesselator.GetTextureSource(block);
            if (part.TexturePrefix != null) textures = new ContainerTextures(textures, part.TexturePrefix);
            if (part.Code.StartsWith("game:waterwheel-") || part.Code.StartsWith("game:transmission-"))
                textures = new MechanicalTextures(api, textures);
            api.Tesselator.TesselateShape(part.Code, shape, out var fitting, textures, selectiveElements: part.Elements);
            return fitting;
        }
        try
        {
            api.Tesselator.TesselateBlock(block, out var mesh);
            if (mesh is { VerticesCount: > 0, IndicesCount: > 0 }) return mesh;
        }
        catch (Exception e) { api.Logger.Debug("[vssttmod] Trying cached mesh for {0}: {1}", part.Code, e.Message); }
        return api.TesselatorManager.GetDefaultBlockMesh(block)?.Clone();
    }

    private bool Load(QuestBlueprint.Stage stage)
    {
        float x0 = float.PositiveInfinity, y0 = x0, z0 = x0;
        float x1 = float.NegativeInfinity, y1 = x1, z1 = x1;
        foreach (var part in stage.Parts)
        {
            var block = api.World.GetBlock(new AssetLocation(part.Code));
            if (block == null || block.IsMissing || block.Code.ToString() != part.Code) return false;
            var mesh = Build(block, part);
            if (mesh == null || mesh.VerticesCount == 0 || mesh.IndicesCount == 0) return false;
            mesh.Translate(part.X, part.Y, part.Z);
            for (int i = 0; i < mesh.VerticesCount * 3; i += 3)
            {
                float x = mesh.xyz[i], y = mesh.xyz[i+1], z = mesh.xyz[i+2];
                x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); z0 = Math.Min(z0, z);
                x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); z1 = Math.Max(z1, z);
            }
            var uploaded = api.Render.UploadMultiTextureMesh(mesh);
            meshes.Add((uploaded, part));
            if (uploaded.meshrefs.Length == 0) return false;
            if (part.Particles) particles.Add(block, part);
        }
        center.Set((x1+x0)/2, (y1+y0)/2, (z1+z0)/2);
        radius = new Vec3f(x1-x0, y1-y0, z1-z0).Length() / 2;
        return float.IsFinite(radius) && radius > 0;
    }

    public override void RenderInteractiveElements(float dt)
    {
        if (!initialized && plan != null)
        {
            initialized = true;
            try { if (!Load(plan.Stages[step])) ClearScene(); }
            catch (Exception e) { Fallback(e); }
        }
        if (meshes.Count > 0)
        {
            api.Render.PushScissor(Bounds, true);
            try { Draw(dt); return; }
            catch (Exception e) { Fallback(e); }
            finally { api.Render.PopScissor(); }
        }
        items.Render(Bounds, id, Bounds.InnerWidth/2, Bounds.InnerHeight/2,
            Math.Min(Bounds.InnerWidth, Bounds.InnerHeight) - 8, dt, true);
    }

    private void Draw(float dt)
    {
        var render = api.Render;
        var shader = render.CurrentActiveShader;
        float scale = (float)(Math.Min(Bounds.InnerWidth, Bounds.InnerHeight) * .47 / radius);
        if (!Paused) Angle = (Angle + dt * 1.2f) % MathF.Tau;
        scene.Identity().Translate(Bounds.renderX + Bounds.InnerWidth/2, Bounds.renderY + Bounds.InnerHeight/2, 450)
            .Scale(scale, -scale, -scale).RotateX(-Pitch).RotateY(Yaw).Translate(-center.X, -center.Y, -center.Z);
        try
        {
            shader.Uniform("rgbaIn", 1f, 1f, 1f, 1f);
            shader.Uniform("rgbaGlowIn", 0f, 0f, 0f, 0f);
            shader.Uniform("applyModelMat", 1);
            shader.Uniform("applyColor", 1);
            shader.Uniform("normalShaded", 1);
            shader.Uniform("noTexture", 0f);
            shader.Uniform("alphaTest", .1f);
            shader.Uniform("overlayOpacity", 0f);
            shader.Uniform("extraGlow", 0);
            shader.UniformMatrix("projectionMatrix", render.CurrentProjectionMatrix);
            foreach (var (mesh, part) in meshes)
            {
                model.Set(scene.Values);
                if (part.Spin != QuestBlueprint.Axis.None)
                {
                    float x = part.X + .5f, y = part.Y + part.PivotY, z = part.Z + .5f;
                    model.Translate(x, y, z);
                    switch (part.Spin)
                    {
                        case QuestBlueprint.Axis.X: model.RotateX(Angle); break;
                        case QuestBlueprint.Axis.Y: model.RotateY(Angle); break;
                        case QuestBlueprint.Axis.Z: model.RotateZ(Angle); break;
                    }
                    model.Translate(-x, -y, -z);
                }
                view.Set(render.CurrentModelviewMatrix).Mul(model);
                shader.UniformMatrix("modelMatrix", model.Values);
                shader.UniformMatrix("modelViewMatrix", view.Values);
                render.RenderMultiTextureMesh(mesh, "tex2d");
            }
            particles.Render(dt, shader, view, Yaw, Pitch);
        }
        finally
        {
            shader.Uniform("applyModelMat", 0);
            shader.Uniform("normalShaded", 0);
            shader.Uniform("applyColor", 1);
            shader.Uniform("noTexture", 0f);
            shader.Uniform("alphaTest", 0f);
            shader.Uniform("extraGlow", 0);
            shader.Uniform("rgbaIn", 1f, 1f, 1f, 1f);
            shader.UniformMatrix("modelViewMatrix", render.CurrentModelviewMatrix);
        }
    }

    private void Fallback(Exception e)
    {
        ClearScene();
        api.Logger.Warning("[vssttmod] Structure {0}, step {1}: {2}", id, step+1, e.Message);
    }

    private void ClearScene()
    {
        foreach (var mesh in meshes) mesh.Mesh.Dispose();
        meshes.Clear();
        particles.Dispose();
    }

    public override void Dispose()
    {
        ClearScene();
        base.Dispose();
    }
}
