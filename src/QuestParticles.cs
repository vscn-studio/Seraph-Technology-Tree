using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VssttMod;

// Read only the emitters requested by the current block state. The world
// particle pool uses a world camera, so keep these instances in preview space.
internal sealed class QuestParticles(ICoreClientAPI api) : IDisposable
{
    private sealed class Particle(IParticlePropertiesProvider source, int color, Vec3d pos)
    {
        public readonly IParticlePropertiesProvider Source = source;
        public readonly int Rgba = color;
        public readonly Vec3d Position = pos;
        public readonly Vec3f Velocity = source.GetVelocity(pos).Clone();
        public readonly float Size = source.Size, Life = source.LifeLength;
        public readonly float Gravity = source.GravityEffect * GlobalConstants.GravityStrengthParticle * 40;
        public float Age;
    }

    private readonly List<IParticlePropertiesProvider> sources = [];
    private readonly List<Particle> live = [];
    private readonly Matrixf matrix = new();
    private MeshRef? quad, cube;
    private float elapsed;

    public void Add(Block block, QuestBlueprint.Part part)
    {
        foreach (var definition in block.ParticleProperties ?? [])
        {
            try
            {
                var source = definition.Clone();
                var origin = block.TopMiddlePos;
                source.basePos.Set(part.X + origin.X, part.Y + origin.Y, part.Z + origin.Z);
                sources.Add(source);
            }
            catch (Exception e) { api.Logger.Warning("[vssttmod] {0} particle: {1}", part.Code, e.Message); }
        }
    }

    private void Tick(float dt)
    {
        for (int i = live.Count-1; i >= 0; i--)
        {
            var p = live[i];
            p.Age += dt;
            if (p.Age >= p.Life) { live.RemoveAt(i); continue; }
            p.Velocity.Y -= p.Gravity * dt;
            p.Position.Add(p.Velocity.X * dt, p.Velocity.Y * dt, p.Velocity.Z * dt);
        }
        foreach (var source in sources)
        {
            float count = Math.Clamp(source.Quantity, 0, 16);
            while (live.Count < 64 && count-- > Random.Shared.NextDouble())
            {
                int color = source.GetRgbaColor(api);
                if (color == 0) continue;
                source.BeginParticle();
                live.Add(new Particle(source, color, source.Pos.Clone()));
            }
        }
    }

    public void Render(float dt, IShaderProgram shader, Matrixf view, float yaw, float pitch)
    {
        if (sources.Count == 0) return;
        try
        {
            elapsed += Math.Clamp(dt, 0, .1f);
            const float tick = 1f / 30;
            while (elapsed >= tick) { elapsed -= tick; Tick(tick); }
            shader.Uniform("applyColor", 0);
            shader.Uniform("noTexture", 1f);
            shader.Uniform("normalShaded", 0);
            shader.Uniform("alphaTest", 0f);
            foreach (var p in live)
            {
                if (p.Life <= 0) continue;
                float progress = p.Age / p.Life;
                var source = p.Source;
                bool flat = source.ParticleModel == EnumParticleModel.Quad;
                float size = (source.SizeEvolve == EvolvingNatFloat.NoValueSet ? p.Size : source.SizeEvolve.nextFloat(p.Size, progress)) * (flat ? .125f : 1f/32);
                float alpha = (byte)(p.Rgba >> 24);
                alpha = Math.Clamp(source.OpacityEvolve == EvolvingNatFloat.NoValueSet ? alpha : source.OpacityEvolve.nextFloat(alpha, progress), 0, 255);
                if (size <= 0 || alpha <= 0) continue;
                matrix.Set(view.Values).Translate(p.Position.X, p.Position.Y, p.Position.Z);
                if (flat) matrix.RotateY(-yaw).RotateX(pitch);
                matrix.Scale(size, size, size);
                shader.UniformMatrix("modelViewMatrix", matrix.Values);
                shader.Uniform("rgbaIn", (byte)p.Rgba / 255f, (byte)(p.Rgba >> 8) / 255f,
                    (byte)(p.Rgba >> 16) / 255f, alpha / 255f);
                shader.Uniform("extraGlow", source.VertexFlags & 255);
                api.Render.RenderMesh(flat ? quad ??= api.Render.UploadMesh(QuadMeshUtil.GetQuad())
                    : cube ??= api.Render.UploadMesh(CubeMeshUtil.GetCube()));
            }
        }
        catch (Exception e)
        {
            Dispose();
            api.Logger.Warning("[vssttmod] Particle preview: {0}", e.Message);
        }
    }

    public void Dispose()
    {
        quad?.Dispose(); cube?.Dispose();
        quad = cube = null;
        sources.Clear();
        live.Clear();
    }
}
