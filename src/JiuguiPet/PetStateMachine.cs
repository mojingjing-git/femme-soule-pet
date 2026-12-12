using System.Drawing;

namespace JiuguiPet;

internal sealed class FloatingParticle
{
    public float X;
    public float Y;
    public float Age;
    public float Lifetime;
    public string Text = "Z";
}

internal readonly record struct QueuedAction(string State, float DurationSec);

internal sealed class PetStateMachine
{
    private readonly SpriteBank _sprites;
    private readonly PetSettings _settings;
    private readonly Random _rng;
    private readonly bool _isClone;

    public string State { get; private set; } = "walk";
    public int FrameIndex { get; private set; }
    public bool FacingRight { get; private set; }

    // Logical sprite bounding-box position in virtual screen coordinates (size = PetSize x PetSize)
    public float X { get; private set; }
    public float Y { get; private set; }
    public float Vx { get; private set; }
    public float Vy { get; private set; }

    public int PetSize { get; private set; }
    public Screen CurrentScreen { get; private set; }

    // Perch on another app's titlebar
    public IntPtr PerchHwnd { get; private set; } = IntPtr.Zero;
    private Rectangle _perchBounds;

    // Drag pendulum physics
    public bool IsDragging { get; private set; }
    public bool IsFalling { get; private set; }
    private float _targetX;
    private float _targetY;
    private float _prevDragX;
    private float _smoothDragVx;
    private float _prevSmoothVx;
    public float PendulumAngle { get; private set; }
    private float _pendulumVel;
    private string _dragZone = "center"; // "left" | "center" | "right"
    private int _kickToggle;
    private float _kickAccMs;

    // Visual polish transforms
    public float VisualOffsetY { get; private set; }
    public float VisualOffsetX { get; private set; }
    public float VisualRotationDeg { get; private set; }
    public float VisualSkewX { get; private set; }
    public float VisualScaleX { get; private set; } = 1f;
    public float VisualScaleY { get; private set; } = 1f;
    private float _landSquash;

    // Side-peek slide animation
    private bool _sidePeekOnLeft;
    private float _sidePeekDuration;
    private float _sidePeekElapsed;

    // Autonomous AI & timers
    private float _frameAccMs;
    private float _stateTimer;
    private float _aiNextDecisionTimer;
    private float _totalTime;
    private int _pokeStreak;
    private float _lastPokeTime = -10f;
    private float _avoidCooldown;
    private readonly Queue<QueuedAction> _queue = new();

    // Floating Zzz particles
    public List<FloatingParticle> Particles { get; } = new();
    private float _zzzAcc;

    public event Action? AngryTriplePokeTriggered;

    public PetStateMachine(SpriteBank sprites, PetSettings settings, Screen initialScreen, bool isClone = false, int? sizeOverride = null)
    {
        _sprites = sprites;
        _settings = settings;
        _isClone = isClone;
        _rng = new Random(Guid.NewGuid().GetHashCode());
        CurrentScreen = initialScreen;
        PetSize = sizeOverride ?? settings.PetSize;

        Rectangle wa = CurrentScreen.WorkingArea;
        X = wa.Left + _rng.Next(Math.Max(1, wa.Width - PetSize));
        Y = wa.Bottom - PetSize;
        FacingRight = _rng.Next(2) == 0;
        Vx = (FacingRight ? 1f : -1f) * WalkSpeed();
        _aiNextDecisionTimer = NextAiInterval();
    }

    private float WalkSpeed() => (_isClone ? _rng.Next(78, 128) : 95f) * (PetSize / 200f);
    private float RunSpeed() => 260f * (PetSize / 200f);
    private float DrunkSpeed() => 46f * (PetSize / 200f);
    private float NextAiInterval() => 4.5f + (float)_rng.NextDouble() * 6.5f;

    public void UpdateSize(int newSize)
    {
        int oldSize = PetSize;
        PetSize = Math.Clamp(newSize, 100, 480);
        if (!IsDragging && !IsFalling && State != "side_peek")
        {
            // Keep feet anchored to current floor (taskbar or perched window)
            Y += oldSize - PetSize;
            ClampHorizontalToFloor();
        }
    }

    public void MoveToScreen(Screen target)
    {
        CurrentScreen = target;
        PerchHwnd = IntPtr.Zero;
        IsDragging = false;
        IsFalling = false;
        Rectangle wa = target.WorkingArea;
        X = wa.Left + (wa.Width - PetSize) * 0.5f;
        Y = wa.Bottom - PetSize;
        SetState("walk", 0f);
    }

    public void SetState(string stateName, float durationSec = 0f, params QueuedAction[] next)
    {
        State = stateName;
        FrameIndex = 0;
        _frameAccMs = 0f;
        _stateTimer = durationSec;
        _queue.Clear();
        foreach (var item in next) _queue.Enqueue(item);
        VisualOffsetX = 0f;
        VisualOffsetY = 0f;
        VisualRotationDeg = 0f;
        VisualSkewX = 0f;

        if (stateName == "side_peek")
        {
            PerchHwnd = IntPtr.Zero;
            IsFalling = false;
            _sidePeekOnLeft = _rng.Next(2) == 0;
            FacingRight = _sidePeekOnLeft; // Default sprite peeks from RIGHT edge; mirror for LEFT edge
            Rectangle b = CurrentScreen.Bounds;
            Rectangle wa = CurrentScreen.WorkingArea;
            X = _sidePeekOnLeft ? b.Left : (b.Right - PetSize);
            int minY = wa.Top + 60;
            int maxY = Math.Max(minY + 10, wa.Bottom - PetSize - 40);
            Y = _rng.Next(minY, maxY);
            Vx = 0f;
            Vy = 0f;
            _sidePeekDuration = durationSec > 0f ? durationSec : 3.4f;
            _sidePeekElapsed = 0f;
            _stateTimer = _sidePeekDuration;
            return;
        }

        if (stateName == "drag_dangling")
        {
            PerchHwnd = IntPtr.Zero;
            Vx = 0f;
            Vy = 0f;
            _dragZone = "center";
            _kickToggle = 0;
            _kickAccMs = 0f;
            FrameIndex = 1; // Centered frame 02
            return;
        }

        // Floor-anchored states
        if (!IsFalling)
        {
            Y = GetFloorY();
            ClampHorizontalToFloor();
        }

        Vx = stateName switch
        {
            "walk" => (FacingRight ? 1f : -1f) * WalkSpeed(),
            "run_panic" => (FacingRight ? 1f : -1f) * RunSpeed(),
            "drunk_dizzy" => (FacingRight ? 1f : -1f) * DrunkSpeed(),
            _ => 0f
        };
    }

    public void TriggerDrinkCombo()
    {
        SetState("drink_sip", 1.35f,
            new QueuedAction("drunk_dizzy", 4.5f),
            new QueuedAction("sleep_passed_out", 7.0f),
            new QueuedAction("walk", 0f));
    }

    public void OnPetHead()
    {
        if (IsDragging) return;
        _pokeStreak = 0;
        SetState("happy_vibing", 3.2f, new QueuedAction("walk", 0f));
    }

    public void OnPoke()
    {
        if (IsDragging) return;
        if (_totalTime - _lastPokeTime < 1.8f) _pokeStreak++;
        else _pokeStreak = 1;
        _lastPokeTime = _totalTime;

        if (_pokeStreak >= 3)
        {
            _pokeStreak = 0;
            SetState("angry_bonk", 2.2f,
                new QueuedAction("run_panic", 2.4f),
                new QueuedAction("walk", 0f));
            AngryTriplePokeTriggered?.Invoke();
        }
        else
        {
            // Flip direction randomly when startled to run away
            FacingRight = _rng.Next(2) == 0;
            SetState("poke_shock", 0.78f,
                new QueuedAction("run_panic", 1.8f),
                new QueuedAction("walk", 0f));
        }
    }

    public void BeginDrag(Point cursorScreen)
    {
        IsDragging = true;
        IsFalling = false;
        PerchHwnd = IntPtr.Zero;
        FacingRight = false; // Keep drag_dangling left/right swing frames aligned with world direction
        SetState("drag_dangling", 0f);
        UpdateDragTarget(cursorScreen);
        _prevDragX = X;
        _smoothDragVx = 0f;
        _prevSmoothVx = 0f;
    }

    public void UpdateDragTarget(Point cursorScreen)
    {
        // Anchor cursor directly to her collar/neck pivot (50% X, 16% Y)
        _targetX = cursorScreen.X - PetSize * 0.50f;
        _targetY = cursorScreen.Y - PetSize * 0.16f;
    }

    public void EndDrag(Point cursorScreen)
    {
        if (!IsDragging) return;
        IsDragging = false;

        CurrentScreen = Screen.FromPoint(cursorScreen);
        Rectangle wa = CurrentScreen.WorkingArea;
        int centerX = (int)(X + PetSize * 0.5f);
        int bottomY = (int)(Y + PetSize);

        // Optional: snap onto top edge of an open desktop window if dropped near its titlebar
        if (_settings.AllowWindowPerch
            && NativeMethods.TryFindPerchWindow(centerX, bottomY, 44, out IntPtr hwnd, out Rectangle wBounds))
        {
            PerchHwnd = hwnd;
            _perchBounds = wBounds;
            Y = wBounds.Top - PetSize;
            ClampHorizontalToFloor();
            PendulumAngle = 0f;
            _pendulumVel = 0f;
            _landSquash = 1f;
            SetState("walk", 0f);
            return;
        }

        PerchHwnd = IntPtr.Zero;
        float floorY = wa.Bottom - PetSize;
        if (Y < floorY - 6f)
        {
            IsFalling = true;
            Vx = Math.Clamp(_smoothDragVx * 0.42f, -380f, 380f);
            Vy = 0f;
        }
        else
        {
            Y = floorY;
            ClampHorizontalToFloor();
            PendulumAngle = 0f;
            _pendulumVel = 0f;
            _landSquash = 1f;
            SetState("walk", 0f);
        }
    }

    private float GetFloorY()
    {
        if (PerchHwnd != IntPtr.Zero) return _perchBounds.Top - PetSize;
        return CurrentScreen.WorkingArea.Bottom - PetSize;
    }

    private (float minX, float maxX) GetFloorSpanX()
    {
        if (PerchHwnd != IntPtr.Zero)
        {
            float left = _perchBounds.Left - PetSize * 0.12f;
            float right = _perchBounds.Right - PetSize * 0.88f;
            if (right > left) return (left, right);
        }
        Rectangle wa = CurrentScreen.WorkingArea;
        return (wa.Left, Math.Max(wa.Left, wa.Right - PetSize));
    }

    private void ClampHorizontalToFloor()
    {
        var (minX, maxX) = GetFloorSpanX();
        X = Math.Clamp(X, minX, maxX);
    }

    public void Tick(float dtSec, Point cursorScreen)
    {
        dtSec = Math.Clamp(dtSec, 0.0005f, 0.04f);
        _totalTime += dtSec;
        float dtMs = dtSec * 1000f;

        if (_avoidCooldown > 0f) _avoidCooldown -= dtSec;

        // Track perched window movement / validity
        if (PerchHwnd != IntPtr.Zero && !IsDragging && !IsFalling)
        {
            if (!NativeMethods.IsWindow(PerchHwnd)
                || !NativeMethods.IsWindowVisible(PerchHwnd)
                || NativeMethods.IsIconic(PerchHwnd)
                || NativeMethods.IsZoomed(PerchHwnd)
                || !NativeMethods.TryGetVisibleWindowBounds(PerchHwnd, out Rectangle updated)
                || updated.Width < 160)
            {
                // Window vanished or minimized -> gracefully fall back down to taskbar
                PerchHwnd = IntPtr.Zero;
                IsFalling = true;
                SetState("drag_dangling", 0f);
                Vy = 0f;
            }
            else
            {
                float dx = updated.Left - _perchBounds.Left;
                _perchBounds = updated;
                X += dx;
                Y = _perchBounds.Top - PetSize;
                ClampHorizontalToFloor();
            }
        }

        // Update floating Zzz particles
        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Age += dtSec;
            p.X += 14f * dtSec;
            p.Y -= 28f * dtSec;
            if (p.Age >= p.Lifetime) Particles.RemoveAt(i);
        }

        // 1. Physics-driven drag pendulum or gravity freefall
        if (IsDragging || IsFalling)
        {
            TickDragAndFall(dtSec, dtMs);
            return;
        }

        // 2. State countdown & chained actions
        if (_stateTimer > 0f)
        {
            _stateTimer -= dtSec;
            if (_stateTimer <= 0f)
            {
                if (_queue.Count > 0)
                {
                    QueuedAction nxt = _queue.Dequeue();
                    SetState(nxt.State, nxt.DurationSec, _queue.ToArray());
                }
                else
                {
                    if (State == "side_peek")
                    {
                        // Return smoothly to taskbar
                        Rectangle wa = CurrentScreen.WorkingArea;
                        X = _sidePeekOnLeft ? wa.Left + 24 : wa.Right - PetSize - 24;
                        Y = wa.Bottom - PetSize;
                        FacingRight = _sidePeekOnLeft;
                    }
                    SetState("walk", 0f);
                }
            }
        }

        // 3. Optional cursor avoidance (flee / duck when mouse approaches)
        if (_settings.AvoidCursor && _avoidCooldown <= 0f && (State == "walk" || State == "idle_stare"))
        {
            float cx = X + PetSize * 0.5f;
            float cy = Y + PetSize * 0.65f;
            float ddx = cursorScreen.X - cx;
            float ddy = cursorScreen.Y - cy;
            float dist = MathF.Sqrt(ddx * ddx + ddy * ddy);
            if (dist < PetSize * 0.58f)
            {
                _avoidCooldown = 2.6f;
                FacingRight = cursorScreen.X < cx; // Run away from cursor
                if (_rng.NextDouble() < 0.35)
                    SetState("peek_hide", 2.0f, new QueuedAction("walk", 0f));
                else
                    SetState("run_panic", 1.5f, new QueuedAction("walk", 0f));
            }
        }

        // 4. Autonomous desktop-pet life AI
        if (_settings.AutoBehavior && State == "walk" && _queue.Count == 0)
        {
            _aiNextDecisionTimer -= dtSec;
            if (_aiNextDecisionTimer <= 0f)
            {
                _aiNextDecisionTimer = NextAiInterval();
                PickAutonomousAction();
            }
        }

        // 5. Frame animation progression (per-state natural pacing)
        SpriteStateSpec spec = _sprites.GetState(State);
        float baseMs = _settings.TargetFps > 0 ? (1000f / _settings.TargetFps) : spec.FrameMs;
        float paceMultiplier = State switch
        {
            "peek_hide" => 4.5f,         // Slow sneaky side-to-side eye glances (~375ms at 12fps)
            "sleep_passed_out" => 3.4f,  // Calm deep breathing (~285ms)
            "happy_vibing" => 2.35f,     // Cheerful rhythmic head-bobbing (~195ms)
            "drink_sip" => 2.25f,        // Readable 6-frame chug sequence (~190ms)
            "drunk_dizzy" => 2.2f,       // Woozy slow sway (~185ms)
            "side_peek" => 2.1f,         // Relaxed side peek boil (~175ms)
            "idle_stare" => 2.0f,        // Calm unblinking stare (~165ms)
            "angry_bonk" => 1.1f,
            "poke_shock" => 1.05f,
            _ => 1.0f                    // walk & run_panic stay crisp 1拍2
        };
        float stepMs = _settings.TargetFps > 0
            ? baseMs * paceMultiplier
            : (State == "peek_hide" ? 375f : State == "happy_vibing" ? 195f : State == "drink_sip" ? 190f : spec.FrameMs);
        _frameAccMs += dtMs;
        if (_frameAccMs >= stepMs)
        {
            _frameAccMs %= stepMs;
            if (!spec.Loop)
                FrameIndex = Math.Min(FrameIndex + 1, spec.Frames.Count - 1);
            else
                FrameIndex = (FrameIndex + 1) % spec.Frames.Count;
        }

        // 6. Horizontal movement along floor / taskbar
        if (State != "side_peek")
        {
            Y = GetFloorY();
            if (MathF.Abs(Vx) > 0.1f)
            {
                X += Vx * dtSec;
                var (minX, maxX) = GetFloorSpanX();
                if (X <= minX)
                {
                    X = minX;
                    Vx = MathF.Abs(Vx);
                    FacingRight = true;
                }
                else if (X >= maxX)
                {
                    X = maxX;
                    Vx = -MathF.Abs(Vx);
                    FacingRight = false;
                }
            }
        }
        else
        {
            // Smooth slide-in and slide-out at screen side edge
            _sidePeekElapsed += dtSec;
            float slideIn = Math.Clamp(_sidePeekElapsed / 0.32f, 0f, 1f);
            float slideOut = Math.Clamp((_sidePeekDuration - _sidePeekElapsed) / 0.32f, 0f, 1f);
            float ease = EaseOutCubic(Math.Min(slideIn, slideOut));
            float hiddenDist = PetSize * 0.72f;
            float offset = (1f - ease) * hiddenDist;
            VisualOffsetX = _sidePeekOnLeft ? -offset : offset;
        }

        // 7. Bottom-locked elastic motion (bottom edge stays 100% flush with taskbar, zero white gap!)
        if (_landSquash > 0f)
            _landSquash = Math.Max(0f, _landSquash - dtSec * 4.5f);

        VisualOffsetY = 0f;
        VisualRotationDeg = 0f;
        VisualSkewX = 0f;
        VisualScaleX = 1f;
        VisualScaleY = 1f;

        if (State == "walk")
        {
            float wave = MathF.Sin(_totalTime * 6.8f);
            float bounce = MathF.Abs(wave);
            VisualSkewX = wave * 0.042f;
            VisualScaleY = 1f + bounce * 0.036f;
            VisualScaleX = 1f - bounce * 0.014f;
        }
        else if (State == "run_panic")
        {
            float wave = MathF.Sin(_totalTime * 14.5f);
            float bounce = MathF.Abs(wave);
            VisualSkewX = (FacingRight ? 0.045f : -0.045f) + wave * 0.050f;
            VisualScaleY = 1f + bounce * 0.048f;
            VisualScaleX = 1f - bounce * 0.018f;
        }
        else if (State == "drunk_dizzy")
        {
            VisualSkewX = MathF.Sin(_totalTime * 2.8f) * 0.072f;
            VisualScaleY = 1f + MathF.Sin(_totalTime * 5.6f) * 0.016f;
        }
        else if (State == "happy_vibing")
        {
            VisualSkewX = MathF.Sin(_totalTime * 5.6f) * 0.038f;
            VisualScaleY = 1f + MathF.Sin(_totalTime * 11.2f) * 0.026f;
            VisualScaleX = 1f - MathF.Sin(_totalTime * 11.2f) * 0.010f;
        }

        if (_landSquash > 0f)
        {
            float s = MathF.Sin(_landSquash * MathF.PI);
            VisualScaleX *= 1f + 0.14f * s;
            VisualScaleY *= 1f - 0.14f * s;
        }

        // 8. Spawn floating Zzz while sleeping
        if (State == "sleep_passed_out")
        {
            _zzzAcc += dtSec;
            if (_zzzAcc >= 0.78f)
            {
                _zzzAcc = 0f;
                Particles.Add(new FloatingParticle
                {
                    X = PetSize * 0.56f,
                    Y = PetSize * 0.45f,
                    Lifetime = 1.6f,
                    Text = "Z"
                });
            }
        }
    }

    private void TickDragAndFall(float dtSec, float dtMs)
    {
        if (IsDragging)
        {
            // Tight, near-instant collar tracking to cursor for crisp 120Hz drag feel
            float follow = 1f - MathF.Exp(-65f * dtSec);
            X += (_targetX - X) * follow;
            Y += (_targetY - Y) * follow;

            float rawVx = Math.Clamp((X - _prevDragX) / dtSec, -2200f, 2200f);
            _prevDragX = X;

            // Low-pass filter velocity so high-rate mouse polling never causes spiky angle jitters
            float velAlpha = 1f - MathF.Exp(-24f * dtSec);
            _smoothDragVx += (rawVx - _smoothDragVx) * velAlpha;
            float ax = Math.Clamp((_smoothDragVx - _prevSmoothVx) / dtSec, -5000f, 5000f);
            _prevSmoothVx = _smoothDragVx;

            // Second-order damped spring pendulum driven by air drag + inertial acceleration
            const float stiffness = 38f;
            const float damping = 5.6f;
            const float airDragGain = 1.55f;
            const float inertiaGain = 0.040f;
            float angAcc = -stiffness * PendulumAngle - damping * _pendulumVel + airDragGain * _smoothDragVx + inertiaGain * ax;
            _pendulumVel += angAcc * dtSec;
            PendulumAngle = Math.Clamp(PendulumAngle + _pendulumVel * dtSec, -34f, 34f);
        }
        else if (IsFalling)
        {
            Vy += 1850f * dtSec;
            X += Vx * dtSec;
            Y += Vy * dtSec;
            Vx *= MathF.Pow(0.25f, dtSec);

            Rectangle wa = CurrentScreen.WorkingArea;
            X = Math.Clamp(X, wa.Left, Math.Max(wa.Left, wa.Right - PetSize));

            float angAcc = -28f * PendulumAngle - 6f * _pendulumVel;
            _pendulumVel += angAcc * dtSec;
            PendulumAngle = Math.Clamp(PendulumAngle + _pendulumVel * dtSec, -34f, 34f);

            float floorY = wa.Bottom - PetSize;
            if (Y >= floorY)
            {
                Y = floorY;
                IsFalling = false;
                PendulumAngle = 0f;
                _pendulumVel = 0f;
                _landSquash = 1f;
                SetState("walk", 0f);
                return;
            }
        }

        // Physics angle -> pose mapping with hysteresis (eliminates frantic hand-vs-frame fight)
        const float enterDeg = 7.5f;
        const float exitDeg = 4.5f;
        if (_dragZone == "center")
        {
            if (PendulumAngle >= enterDeg) _dragZone = "left";
            else if (PendulumAngle <= -enterDeg) _dragZone = "right";
        }
        else if (_dragZone == "left")
        {
            if (PendulumAngle < exitDeg) _dragZone = "center";
        }
        else if (_dragZone == "right")
        {
            if (PendulumAngle > -exitDeg) _dragZone = "center";
        }

        if (_dragZone == "left")
        {
            FrameIndex = 0; // Frame 01: body/tail swung left
        }
        else if (_dragZone == "right")
        {
            FrameIndex = 2; // Frame 03: body/tail swung right
        }
        else
        {
            _kickAccMs += dtMs;
            if (_kickAccMs >= 230f)
            {
                _kickAccMs %= 230f;
                _kickToggle = 1 - _kickToggle;
            }
            FrameIndex = _kickToggle == 0 ? 1 : 3; // Calmly alternate centered kicking frames 02 <-> 04
        }

        // Soft residual rotation blended on top of sprite's built-in swing pose
        float builtIn = _dragZone == "left" ? 9f : (_dragZone == "right" ? -9f : 0f);
        VisualRotationDeg = (PendulumAngle - builtIn) * 0.65f + builtIn * 0.22f;
        VisualSkewX = 0f;
        VisualOffsetX = 0f;
        VisualOffsetY = 0f;
        VisualScaleX = 1f;
        VisualScaleY = 1f;
    }

    private void PickAutonomousAction()
    {
        double roll = _rng.NextDouble();
        if (roll < 0.24)
        {
            SetState("idle_stare", 2.2f + (float)_rng.NextDouble() * 2.2f, new QueuedAction("walk", 0f));
        }
        else if (roll < 0.42)
        {
            SetState("peek_hide", 3.4f + (float)_rng.NextDouble() * 2.0f, new QueuedAction("walk", 0f));
        }
        else if (roll < 0.58)
        {
            if (_rng.NextDouble() < 0.55)
                TriggerDrinkCombo();
            else
                SetState("drink_sip", 1.35f, new QueuedAction("drunk_dizzy", 3.6f), new QueuedAction("walk", 0f));
        }
        else if (roll < 0.72)
        {
            SetState("happy_vibing", 2.6f + (float)_rng.NextDouble() * 1.8f, new QueuedAction("walk", 0f));
        }
        else if (roll < 0.85 && PerchHwnd == IntPtr.Zero && !_isClone)
        {
            SetState("side_peek", 3.6f);
        }
        else if (roll < 0.94)
        {
            // Random sprint burst
            FacingRight = _rng.Next(2) == 0;
            SetState("run_panic", 1.4f + (float)_rng.NextDouble() * 1.0f, new QueuedAction("walk", 0f));
        }
        else
        {
            // Reverse walk direction
            FacingRight = !FacingRight;
            Vx = (FacingRight ? 1f : -1f) * WalkSpeed();
        }
    }

    private static float EaseOutCubic(float t)
    {
        float u = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - u * u * u;
    }
}
