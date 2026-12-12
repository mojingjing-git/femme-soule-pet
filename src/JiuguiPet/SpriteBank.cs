using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JiuguiPet;

internal sealed class SpriteStateSpec
{
    [JsonPropertyName("frames")]
    public List<string> Frames { get; set; } = new();

    [JsonPropertyName("frame_ms")]
    public int FrameMs { get; set; } = 90;

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;

    [JsonPropertyName("anchor")]
    public string Anchor { get; set; } = "bottom";
}

internal sealed class SpriteManifest
{
    [JsonPropertyName("states")]
    public Dictionary<string, SpriteStateSpec> States { get; set; } = new();
}

internal sealed class SpriteBank : IDisposable
{
    private readonly Dictionary<string, Bitmap> _frames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string FileName, int Size), Bitmap> _scaledCache = new();
    private byte[]? _pokeWavBytes;
    private GCHandle _pokeWavHandle;
    public SpriteManifest Manifest { get; }
    public Icon AppIcon { get; }

    public SpriteBank()
    {
        Assembly asm = Assembly.GetExecutingAssembly();

        using (Stream? iconStream = asm.GetManifestResourceStream("app.ico"))
        {
            AppIcon = iconStream != null ? new Icon(iconStream) : SystemIcons.Application;
        }

        using (Stream? wavStream = asm.GetManifestResourceStream("audio/poke.wav"))
        {
            if (wavStream != null)
            {
                using var ms = new MemoryStream();
                wavStream.CopyTo(ms);
                _pokeWavBytes = ms.ToArray();
                _pokeWavHandle = GCHandle.Alloc(_pokeWavBytes, GCHandleType.Pinned);
            }
        }

        using (Stream manifestStream = asm.GetManifestResourceStream("sprites/manifest.json")
               ?? throw new InvalidOperationException("Embedded sprites/manifest.json not found."))
        {
            Manifest = JsonSerializer.Deserialize<SpriteManifest>(manifestStream)
                       ?? throw new InvalidOperationException("Failed to deserialize manifest.json.");
        }

        foreach (SpriteStateSpec state in Manifest.States.Values)
        {
            foreach (string fileName in state.Frames)
            {
                if (_frames.ContainsKey(fileName)) continue;
                using Stream imgStream = asm.GetManifestResourceStream($"sprites/{fileName}")
                    ?? throw new InvalidOperationException($"Embedded sprite sprites/{fileName} not found.");
                using var raw = new Bitmap(imgStream);
                // Convert immediately to Format32bppPArgb for fast, clean alpha compositing
                var pargb = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(pargb))
                {
                    g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                }
                _frames[fileName] = pargb;
            }
        }
    }

    public SpriteStateSpec GetState(string stateName)
    {
        return Manifest.States.TryGetValue(stateName, out var spec)
            ? spec
            : Manifest.States["walk"];
    }

    public Bitmap GetFrame(string stateName, int frameIndex)
    {
        SpriteStateSpec spec = GetState(stateName);
        int idx = Math.Abs(frameIndex) % spec.Frames.Count;
        return _frames[spec.Frames[idx]];
    }

    /// <summary>
    /// Returns a high-quality pre-scaled Format32bppPArgb frame cached at targetSize,
    /// avoiding expensive per-frame 512x512 Bicubic resampling during 120Hz drags/falls.
    /// </summary>
    public Bitmap GetScaledFrame(string stateName, int frameIndex, int targetSize)
    {
        SpriteStateSpec spec = GetState(stateName);
        int idx = Math.Abs(frameIndex) % spec.Frames.Count;
        string fname = spec.Frames[idx];
        var key = (fname, targetSize);
        if (_scaledCache.TryGetValue(key, out Bitmap? cached))
            return cached;

        // Keep cache bounded across size changes
        if (_scaledCache.Count > 140)
        {
            foreach (Bitmap old in _scaledCache.Values) old.Dispose();
            _scaledCache.Clear();
        }

        Bitmap src = _frames[fname];
        if (src.Width == targetSize && src.Height == targetSize)
            return src;

        var scaled = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(scaled))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, targetSize, targetSize);
        }
        _scaledCache[key] = scaled;
        return scaled;
    }

    public void PlayPokeSound()
    {
        if (!_pokeWavHandle.IsAllocated) return;
        NativeMethods.PlaySound(
            _pokeWavHandle.AddrOfPinnedObject(),
            IntPtr.Zero,
            NativeMethods.SND_MEMORY | NativeMethods.SND_ASYNC | NativeMethods.SND_NODEFAULT);
    }

    public void Dispose()
    {
        if (_pokeWavHandle.IsAllocated)
        {
            NativeMethods.PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
            _pokeWavHandle.Free();
        }
        foreach (Bitmap bmp in _scaledCache.Values) bmp.Dispose();
        _scaledCache.Clear();
        foreach (Bitmap bmp in _frames.Values) bmp.Dispose();
        _frames.Clear();
        AppIcon.Dispose();
    }
}
