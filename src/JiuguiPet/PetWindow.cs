using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace JiuguiPet;

internal sealed class PetWindow : Form
{
    private readonly SpriteBank _sprites;
    private readonly PetSettings _settings;
    public PetStateMachine Brain { get; }
    private readonly ContextMenuStrip _contextMenu;

    private NativeMethods.LayeredSurface? _surface;
    private Font _zzzFont = new("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Stopwatch _stepClock = Stopwatch.StartNew();
    private long _lastStepTicks;

    // Dirty-tracking to skip pixel redraws when only window position moved
    private string _lastDrawnState = string.Empty;
    private int _lastDrawnFrame = -1;
    private bool _lastDrawnFacing;
    private int _lastDrawnSize;
    private byte _lastDrawnOpacity;
    private float _lastDrawnRot = float.NaN;
    private float _lastDrawnSkew = float.NaN;
    private float _lastDrawnSx = float.NaN;
    private float _lastDrawnSy = float.NaN;
    private float _lastDrawnOx = float.NaN;
    private float _lastDrawnOy = float.NaN;
    private Point _lastWinPos = new(int.MinValue, int.MinValue);

    private bool _mouseDown;
    private bool _dragStarted;
    private Point _downScreenPt;
    private bool _clickThroughApplied;

    private int CanvasSize => (int)Math.Ceiling(Brain.PetSize * 1.40);
    private int PadSide => (CanvasSize - Brain.PetSize) / 2;
    private int PadTop => CanvasSize - Brain.PetSize;

    public PetWindow(SpriteBank sprites, PetSettings settings, Screen screen, ContextMenuStrip contextMenu, bool isClone = false, int? sizeOverride = null)
    {
        _sprites = sprites;
        _settings = settings;
        _contextMenu = contextMenu;
        Brain = new PetStateMachine(sprites, settings, screen, isClone, sizeOverride);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = false;

        MouseDown += OnPetMouseDown;
        MouseMove += OnPetMouseMove;
        MouseUp += OnPetMouseUp;
        DoubleClick += OnPetDoubleClick;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED
                        | NativeMethods.WS_EX_TOOLWINDOW
                        | NativeMethods.WS_EX_TOPMOST
                        | NativeMethods.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public void ShowNoActivate()
    {
        if (!Visible) base.Show();
        ApplyClickThrough(_settings.ClickThrough);
        EnsureTopMost();
        _lastStepTicks = _stepClock.ElapsedTicks;
        InvalidateDrawCache();
        RenderFrame(forceRedraw: true);
    }

    public void ApplyClickThrough(bool enabled)
    {
        if (!IsHandleCreated) return;
        if (_clickThroughApplied == enabled) return;
        _clickThroughApplied = enabled;
        long ex = NativeMethods.GetExStyle(Handle);
        if (enabled) ex |= NativeMethods.WS_EX_TRANSPARENT;
        else ex &= ~NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetExStyle(Handle, ex);
    }

    public void EnsureTopMost()
    {
        if (!IsHandleCreated || !Visible) return;
        NativeMethods.SetWindowPos(
            Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE);
    }

    public void StepAndRender()
    {
        if (!IsHandleCreated || !Visible) return;
        long now = _stepClock.ElapsedTicks;
        float dtSec = (float)(now - _lastStepTicks) / Stopwatch.Frequency;
        if (dtSec < 0.002f) return; // Guard against sub-2ms double-ticks
        _lastStepTicks = now;

        Brain.Tick(dtSec, Cursor.Position);
        RenderFrame(forceRedraw: false);
    }

    private void InvalidateDrawCache()
    {
        _lastDrawnFrame = -1;
        _lastWinPos = new Point(int.MinValue, int.MinValue);
    }

    public void RenderFrame(bool forceRedraw = false)
    {
        if (!IsHandleCreated) return;
        int cSize = CanvasSize;
        if (_surface == null || _surface.Width != cSize || _surface.Height != cSize)
        {
            _surface?.Dispose();
            _surface = new NativeMethods.LayeredSurface(cSize, cSize);
            _zzzFont.Dispose();
            _zzzFont = new Font("Segoe UI", Math.Max(11f, Brain.PetSize * 0.085f), FontStyle.Bold, GraphicsUnit.Pixel);
            InvalidateDrawCache();
            forceRedraw = true;
        }

        SpriteStateSpec spec = _sprites.GetState(Brain.State);
        int pSize = Brain.PetSize;
        int spriteOffsetX;
        int spriteOffsetY;
        float pivotX;
        float pivotY;

        if (spec.Anchor == "center")
        {
            spriteOffsetX = PadSide;
            spriteOffsetY = PadSide;
            pivotX = spriteOffsetX + pSize * 0.50f;
            pivotY = spriteOffsetY + pSize * 0.16f;
        }
        else if (spec.Anchor == "right")
        {
            spriteOffsetX = Brain.FacingRight ? 0 : (cSize - pSize);
            spriteOffsetY = PadSide;
            pivotX = Brain.FacingRight ? 0 : cSize;
            pivotY = spriteOffsetY + pSize * 0.50f;
        }
        else
        {
            spriteOffsetX = PadSide;
            spriteOffsetY = PadTop;
            pivotX = spriteOffsetX + pSize * 0.50f;
            pivotY = cSize;
        }

        var winPos = new Point(
            (int)MathF.Round(Brain.X - spriteOffsetX),
            (int)MathF.Round(Brain.Y - spriteOffsetY));

        bool hasParticles = Brain.Particles.Count > 0;
        bool pixelsChanged = forceRedraw
            || hasParticles
            || _lastDrawnState != Brain.State
            || _lastDrawnFrame != Brain.FrameIndex
            || _lastDrawnFacing != Brain.FacingRight
            || _lastDrawnSize != pSize
            || _lastDrawnOpacity != _settings.Opacity
            || MathF.Abs(_lastDrawnRot - Brain.VisualRotationDeg) > 0.05f
            || MathF.Abs(_lastDrawnSkew - Brain.VisualSkewX) > 0.0008f
            || MathF.Abs(_lastDrawnSx - Brain.VisualScaleX) > 0.001f
            || MathF.Abs(_lastDrawnSy - Brain.VisualScaleY) > 0.001f
            || MathF.Abs(_lastDrawnOx - Brain.VisualOffsetX) > 0.15f
            || MathF.Abs(_lastDrawnOy - Brain.VisualOffsetY) > 0.15f;

        if (!pixelsChanged)
        {
            if (winPos != _lastWinPos)
            {
                _surface.MoveOnly(Handle, winPos);
                _lastWinPos = winPos;
            }
            return;
        }

        // Fetch pre-scaled 1:1 sprite (already Bicubic-filtered once) -> ultra-fast Bilinear draw
        Bitmap frameBmp = _sprites.GetScaledFrame(Brain.State, Brain.FrameIndex, pSize);

        using (Graphics g = Graphics.FromImage(_surface.CanvasBitmap))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            bool needsTransform = Brain.FacingRight
                || MathF.Abs(Brain.VisualSkewX) > 0.0005f
                || MathF.Abs(Brain.VisualRotationDeg) > 0.05f
                || MathF.Abs(Brain.VisualScaleX - 1f) > 0.001f
                || MathF.Abs(Brain.VisualScaleY - 1f) > 0.001f;

            float yTuck = spec.Anchor == "bottom" ? 1f : 0f;

            if (!needsTransform)
            {
                g.DrawImageUnscaled(frameBmp,
                    (int)MathF.Round(spriteOffsetX + Brain.VisualOffsetX),
                    (int)MathF.Round(spriteOffsetY + Brain.VisualOffsetY + yTuck));
            }
            else
            {
                GraphicsState saved = g.Save();
                g.TranslateTransform(pivotX + Brain.VisualOffsetX, pivotY + Brain.VisualOffsetY);
                if (MathF.Abs(Brain.VisualSkewX) > 0.0005f)
                {
                    using var shearMat = new Matrix();
                    shearMat.Shear(Brain.VisualSkewX, 0f);
                    g.MultiplyTransform(shearMat);
                }
                if (MathF.Abs(Brain.VisualRotationDeg) > 0.05f)
                    g.RotateTransform(Brain.VisualRotationDeg);
                float sx = Brain.VisualScaleX * (Brain.FacingRight ? -1f : 1f);
                float sy = Brain.VisualScaleY;
                if (MathF.Abs(sx - 1f) > 0.001f || MathF.Abs(sy - 1f) > 0.001f)
                    g.ScaleTransform(sx, sy);

                float drawX = Brain.FacingRight
                    ? -(spriteOffsetX + pSize - pivotX)
                    : (spriteOffsetX - pivotX);
                float drawY = (spriteOffsetY - pivotY) + yTuck;
                g.DrawImage(frameBmp, drawX, drawY, pSize, pSize);
                g.Restore(saved);
            }

            if (hasParticles)
            {
                foreach (FloatingParticle p in Brain.Particles)
                {
                    float t = p.Age / p.Lifetime;
                    float alpha = t < 0.25f ? (t / 0.25f) : (1f - (t - 0.25f) / 0.75f);
                    int a = Math.Clamp((int)(alpha * 235), 0, 255);
                    if (a <= 2) continue;
                    float px = spriteOffsetX + p.X;
                    float py = spriteOffsetY + p.Y;
                    using var outlineBrush = new SolidBrush(Color.FromArgb(a, 18, 20, 28));
                    using var fillBrush = new SolidBrush(Color.FromArgb(a, 232, 236, 248));
                    g.DrawString(p.Text, _zzzFont, outlineBrush, px + 1.5f, py + 1.5f);
                    g.DrawString(p.Text, _zzzFont, outlineBrush, px - 1f, py - 1f);
                    g.DrawString(p.Text, _zzzFont, fillBrush, px, py);
                }
            }
        }

        _surface.Present(Handle, winPos, _settings.Opacity);

        _lastDrawnState = Brain.State;
        _lastDrawnFrame = Brain.FrameIndex;
        _lastDrawnFacing = Brain.FacingRight;
        _lastDrawnSize = pSize;
        _lastDrawnOpacity = _settings.Opacity;
        _lastDrawnRot = Brain.VisualRotationDeg;
        _lastDrawnSkew = Brain.VisualSkewX;
        _lastDrawnSx = Brain.VisualScaleX;
        _lastDrawnSy = Brain.VisualScaleY;
        _lastDrawnOx = Brain.VisualOffsetX;
        _lastDrawnOy = Brain.VisualOffsetY;
        _lastWinPos = winPos;
    }

    private void OnPetMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            _contextMenu.Show(Cursor.Position);
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            _mouseDown = true;
            _dragStarted = false;
            _downScreenPt = Cursor.Position;
            Capture = true;
        }
    }

    private void OnPetMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_mouseDown) return;
        Point cur = Cursor.Position;
        if (!_dragStarted)
        {
            float dx = cur.X - _downScreenPt.X;
            float dy = cur.Y - _downScreenPt.Y;
            if (MathF.Sqrt(dx * dx + dy * dy) > 5f)
            {
                _dragStarted = true;
                Brain.BeginDrag(cur);
            }
        }
        if (_dragStarted)
        {
            Brain.UpdateDragTarget(cur);
            // Drive immediate render during drag so WM_MOUSEMOVE burst never starves WM_TIMER
            double elapsedMs = (_stepClock.ElapsedTicks - _lastStepTicks) * 1000.0 / Stopwatch.Frequency;
            if (elapsedMs >= 6.5)
            {
                StepAndRender();
            }
        }
    }

    private void OnPetMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !_mouseDown) return;
        _mouseDown = false;
        Capture = false;
        if (_dragStarted)
        {
            _dragStarted = false;
            Brain.EndDrag(Cursor.Position);
            StepAndRender();
        }
        else
        {
            if (_settings.SoundEnabled)
                _sprites.PlayPokeSound();
            Brain.OnPoke();
            RenderFrame(forceRedraw: true);
        }
    }

    private void OnPetDoubleClick(object? sender, EventArgs e)
    {
        if (!_dragStarted)
        {
            Brain.OnPetHead();
            RenderFrame(forceRedraw: true);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _surface?.Dispose();
            _zzzFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
