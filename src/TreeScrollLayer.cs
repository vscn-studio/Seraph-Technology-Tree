using Cairo;
using Vintagestory.API.Client;

namespace VssttMod;

// Rasterize each visible tile once. Panning changes only the draw coordinates and scissor.
internal sealed class TreeScrollLayer(ICoreClientAPI client, ElementBounds bounds, double scale,
    Func<(double X, double Y, double Width, double Height)> viewport, Action<Context> draw)
    : GuiElement(client, bounds)
{
    private const int Tile = 1024;
    private readonly Dictionary<(int, int), LoadedTexture> tiles = [];

    public override void ComposeElements(Context ctx, ImageSurface surface) => Bounds.CalcWorldBounds();

    public override void RenderInteractiveElements(float deltaTime)
    {
        var (x, y, w, h) = viewport();
        int left = (int)Math.Round(x * scale), top = (int)Math.Round(y * scale);
        int width = (int)Math.Ceiling(w * scale), height = (int)Math.Ceiling(h * scale);
        api.Render.PushScissor(Bounds, true);
        try
        {
            for (int ty = top / Tile * Tile; ty < Math.Min(height, top + Bounds.InnerHeight); ty += Tile)
            for (int tx = left / Tile * Tile; tx < Math.Min(width, left + Bounds.InnerWidth); tx += Tile)
            {
                int tw = Math.Min(Tile, width - tx), th = Math.Min(Tile, height - ty);
                if (!tiles.TryGetValue((tx, ty), out var texture))
                {
                    using var surface = new ImageSurface(Format.Argb32, tw, th);
                    using var ctx = new Context(surface);
                    ctx.Translate(-tx, -ty);
                    ctx.Scale(scale, scale);
                    draw(ctx);
                    texture = new LoadedTexture(api);
                    generateTexture(surface, ref texture, false);
                    tiles.Add((tx, ty), texture);
                }
                Render2DTexture(texture.TextureId, Math.Round(Bounds.renderX) + tx - left,
                    Math.Round(Bounds.renderY) + ty - top, tw, th);
            }
        }
        finally { api.Render.PopScissor(); }
    }

    public void Clear()
    {
        foreach (var tile in tiles.Values) tile.Dispose();
        tiles.Clear();
    }

    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }
}
