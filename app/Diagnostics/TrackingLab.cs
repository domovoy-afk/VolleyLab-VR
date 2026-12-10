using System;
using Godot;
using VolleyLab.Calibration;
using VolleyLab.BallPhysics;
using VolleyLab.Data;
using VolleyLab.Tracking;
using VolleyLab.Training;
using N = System.Numerics;

namespace VolleyLab.Diagnostics;

public partial class TrackingLab : Node3D
{
    private const float AutoIntervalSeconds = 3f;
    private const float AutoResultSeconds = 0.85f;
    private readonly HandFilter _leftFilter = new();
    private readonly HandFilter _rightFilter = new();
    private readonly CalibrationCapture _capture = new();
    private readonly PlatformFeedback _feedback = new();
    private readonly Vector3?[] _leftJoints = new Vector3?[OpenXrHands.JointCount];
    private readonly Vector3?[] _rightJoints = new Vector3?[OpenXrHands.JointCount];
    private XRCamera3D _head = null!;
    private Camera3D _desktop = null!;
    private HandDisplay _leftDisplay = null!;
    private HandDisplay _rightDisplay = null!;
    private Label3D _status = null!;
    private Label3D _title = null!;
    private Node3D _panel = null!;
    private ServeDrill _drill = null!;
    private BlockDrill _block = null!;
    private bool _blocking;
    private enum MenuPage { Exercise, Home, Settings, History }
    private MenuPage _menu;
    private TrainingProgress _progress = null!;
    private readonly FrameTimingLog _frameTiming = new();
    private bool _training;
    private bool _automatic;
    private int _autoCompleted;
    private float _autoDelay;
    private Label3D[] _controls = null!;
    private MeshInstance3D _platform = null!;
    private StandardMaterial3D _platformMaterial = null!;
    private OpenXRInterface? _xr;
    private Profile[] _profiles = Array.Empty<Profile>();
    private bool _simulated;
    private bool _capturing;
    private bool _replace;
    private bool _logging;
    private bool _focused;
    private int _simulation = 1;
    private int _gazeTarget = -1;
    private bool _gazeActivated;
    private bool _pinchArmed;
    private bool _confirmClear;
    private float _gazeTime;
    private float _stableTime;
    private float _refresh;
    private PlatformState _lastStatus;
    private float _logTimer;
    private float _captureDelay;
    private string _message = "";
    private Vector3 HeadPosition => _simulated ? _desktop.Position : _head.Position;
    private Vector3 StandingPosition => HeadPosition with { Y = 0 };
    private TrainingSeries CurrentSeries => _blocking ? _block.Series : _drill.Series;
    private bool AttemptActive => _blocking ? _block.AttemptActive : _drill.AttemptActive;
    private bool ExercisePaused => _blocking ? _block.Paused : _drill.Paused;

    public override void _Ready()
    {
        _head = GetNode<XRCamera3D>("Origin/Head");
        _desktop = GetNode<Camera3D>("Desktop");
        var origin = GetNode<XROrigin3D>("Origin");
        _panel = GetNode<Node3D>("Panel");
        _status = _panel.GetNode<Label3D>("Status");
        _title = _panel.GetNode<Label3D>("Title");
        _controls = new[] { _panel.GetNode<Label3D>("Calibration"), _panel.GetNode<Label3D>("Log"),
            _panel.GetNode<Label3D>("Mode"), _panel.GetNode<Label3D>("Block"), _panel.GetNode<Label3D>("Menu"),
            _panel.GetNode<Label3D>("Extra") };
        _drill = origin.GetNode<ServeDrill>("ServeDrill");
        _block = origin.GetNode<BlockDrill>("BlockDrill");
        _leftDisplay = new HandDisplay(origin);
        _rightDisplay = new HandDisplay(origin);
        _platform = GetNode<MeshInstance3D>("Origin/Platform");
        ((BoxMesh)_platform.Mesh).Size = new Vector3(
            ContactSurface.HalfWidth * 2, ContactSurface.HalfThickness * 2, ContactSurface.HalfLength * 2);
        _platformMaterial = (StandardMaterial3D)_platform.MaterialOverride;
        _simulated = OS.HasFeature("pc") && Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--simulate");
        _xr = _simulated ? null : XRServer.FindInterface("OpenXR") as OpenXRInterface;
        if (_xr is { } xr)
        {
            xr.SessionFocussed += OnFocused;
            xr.SessionVisible += OnUnfocused;
            xr.SessionStopping += OnUnfocused;
            xr.PoseRecentered += ResetTracking;
            if (!xr.IsInitialized())
                xr.Initialize();
            if (xr.IsInitialized())
            {
                GetViewport().UseXR = true;
                _head.Current = true;
                DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            }
        }
        if (!GetViewport().UseXR)
            _desktop.Current = true;
        _profiles = CalibrationStorage.Load(_simulated);
        _progress = new TrainingProgress(_simulated);
        _drill.SeriesCompleted += series => _progress.Record(false, series);
        _block.SeriesCompleted += series => _progress.Record(true, series);
        _controls[0].Text = "Калибровка";
        _controls[1].Text = "Лог: выкл.";
        ShowMenu(MenuPage.Home);
        if (OS.IsDebugBuild() && Array.Exists(OS.GetCmdlineUserArgs(), arg => arg == "--replay-last-serve"))
            ServeDrill.ReplayLastServe(CalibrationStorage.DiagnosticPath("last-serve.json", _simulated));
    }

    public override void _ExitTree()
    {
        _frameTiming.Stop();
        if (_xr is not { } xr)
            return;
        xr.SessionFocussed -= OnFocused;
        xr.SessionVisible -= OnUnfocused;
        xr.SessionStopping -= OnUnfocused;
        xr.PoseRecentered -= ResetTracking;
    }

    private void OnFocused() => _focused = true;
    private void OnUnfocused()
    {
        _focused = false;
        _frameTiming.ResetWindow();
        ResetTracking();
        _gazeTarget = -1;
    }

    private void ResetTracking()
    {
        _leftFilter.Reset();
        _rightFilter.Reset();
        _capture.Reset();
        _feedback.Reset();
        _drill.InvalidateTracking();
        _block.InvalidateTracking();
        _stableTime = 0;
        _pinchArmed = false;
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || !_simulated)
            return;
        switch (key.Keycode)
        {
            case Key.Key1: _simulation = 1; break;
            case Key.Key2: _simulation = 2; break;
            case Key.Key3: _simulation = 3; break;
            case Key.Key4: _simulation = 4; break;
            case Key.Key5: _simulation = 5; break;
            case Key.C when _menu == MenuPage.Exercise: Activate(0); break;
            case Key.L when _menu == MenuPage.Exercise: Activate(1); break;
            case Key.T: SetTraining(_menu == MenuPage.Home || !_training && !_blocking); break;
            case Key.B: SetTraining(false, blocking: true); break;
            case Key.D: SetTraining(false); break;
            case Key.Escape: ShowMenu(MenuPage.Home); break;
            case Key.M: ShowMenu(MenuPage.Settings); break;
            case Key.H: ShowMenu(MenuPage.History); break;
            case Key.F1 when _menu == MenuPage.Settings: Activate(0); break;
            case Key.F2 when _menu == MenuPage.Settings: Activate(1); break;
            case Key.F3 when _menu == MenuPage.Settings: Activate(3); break;
            case Key.F4 when _menu == MenuPage.Settings: Activate(4); break;
            case Key.F5 when _menu == MenuPage.Settings: Activate(5); break;
            case Key.Delete when _menu == MenuPage.History: Activate(3); break;
            case Key.P when _training || _blocking: Activate(3); break;
            case Key.A when _training || _blocking: Activate(5); break;
            case Key.Space when _training || _blocking: Activate(0); break;
            case Key.Key6: _simulation = 6; break;
            case Key.Key7: _simulation = 7; break;
            case Key.Key8: _simulation = 8; break;
            case Key.Key9: _simulation = 9; break;
        }
    }

    public override void _Process(double delta)
    {
        if (_frameTiming.Enabled && (_focused || _simulated))
        {
            if (_training && !_drill.Paused)
                _frameTiming.Sample("receive", _drill.InFlight);
            if (_blocking && !_block.Paused)
                _frameTiming.Sample("block", _block.InFlight);
        }
        var seconds = (float)delta;
        var leftRaw = ReadHand(true, _leftJoints);
        var rightRaw = ReadHand(false, _rightJoints);
        if (_focused)
            UpdateGaze(seconds, ReadPinch(leftRaw, _leftJoints, rightRaw, _rightJoints));
        var left = _leftFilter.Update(leftRaw, seconds);
        var right = _rightFilter.Update(rightRaw, seconds);
        var head = HeadPosition;
        var rightAxis = _simulated ? Vector3.Right : _head.Basis.X with { Y = 0 };
        rightAxis = rightAxis.LengthSquared() > 0.001f ? rightAxis.Normalized() : Vector3.Right;
        var leftArm = ReadArm(true, left, head, rightAxis);
        var rightArm = ReadArm(false, right, head, rightAxis);
        var pose = PlatformDetector.Measure(left, right, leftArm, rightArm, OpenXrHands.ToNumerics(rightAxis));
        bool smooth = pose.HasValue && !_leftFilter.MovingTooFast && !_rightFilter.MovingTooFast
            && seconds > 0 && seconds <= 0.15f;
        _stableTime = smooth ? _stableTime + seconds : 0;
        bool stable = _stableTime >= 0.25f;
        if (_capturing)
            UpdateCapture(pose, stable, seconds);
        bool reliable = !_leftFilter.RejectedJump && !_rightFilter.RejectedJump
            && seconds > 0 && seconds <= 0.15f;
        var measuredState = PlatformDetector.Evaluate(pose, _profiles, reliable);
        bool trackingAvailable = pose.HasValue && reliable;
        if (_training)
            _drill.Sample(pose, measuredState, trackingAvailable, head);
        if (_blocking)
            _block.Sample(left, _leftJoints, right, _rightJoints, head, reliable);
        UpdateAutomatic(seconds);
        var (state, visualPose) = _feedback.Update(pose, measuredState, seconds);
        var color = state switch
        {
            PlatformState.Recognized => new Color("72f3a5"),
            PlatformState.Adjust => new Color("ffd166"),
            PlatformState.Separated => new Color("ff7282"),
            _ => new Color("98a4b3")
        };
        _leftDisplay.Show(_leftJoints, left, leftArm, color);
        _rightDisplay.Show(_rightJoints, right, rightArm, color);
        DrawPlatform(_blocking ? null : visualPose, state, color);
        _refresh += seconds;
        if (state != _lastStatus || _refresh >= 0.12f)
        {
            _lastStatus = state;
            _refresh = 0;
            UpdateStatus(pose, state, left, right, leftArm, rightArm, color);
        }

        if (_logging && (_logTimer += seconds) >= 1)
        {
            _logTimer = 0;
            WriteLog(state, left.Source, right.Source, leftArm.Source, rightArm.Source);
        }
    }

    private HandPose ReadHand(bool left, Vector3?[] joints)
    {
        if (!_simulated)
        {
            if (_focused)
                return OpenXrHands.Read(left, joints, _blocking || _menu != MenuPage.Exercise);
            Array.Clear(joints);
            return default;
        }

        Array.Clear(joints);
        if (_simulation == 4 || (_simulation == 3 && left))
            return default;
        float sign = left ? -1 : 1;
        if (_simulation is 7 or 8 or 9)
        {
            float palmHeight = HeadPosition.Y + (_simulation == 9 ? 0.55f : -0.08f);
            var palm = StandingPosition + new Vector3(sign * 0.19f, palmHeight, -0.63f);
            var fingerDirection = _simulation == 8 ? new Vector3(0, 0.42f, 0.91f).Normalized() : Vector3.Up;
            joints[0] = palm;
            joints[1] = palm - fingerDirection * 0.08f;
            joints[7] = palm + fingerDirection * 0.065f - Vector3.Right * (sign * 0.04f);
            joints[12] = palm + fingerDirection * 0.09f;
            joints[22] = palm + fingerDirection * 0.065f + Vector3.Right * (sign * 0.04f);
            return new(OpenXrHands.ToNumerics(joints[1]!.Value), N.Quaternion.Identity, PoseSource.Simulated);
        }
        float gap = _simulation == 2 ? 0.19f : 0.035f;
        float height = _simulation is 5 or 6 ? 1.19f : 1.34f;
        var wrist = StandingPosition + new Vector3(sign * gap, height, -0.52f);
        joints[1] = wrist;
        joints[0] = wrist + new Vector3(0, 0, -0.045f);
        for (int i = 2; i < joints.Length; i++)
        {
            int finger = i < 6 ? 0 : 1 + (i - 6) / 5;
            int segment = i < 6 ? i - 2 : (i - 6) % 5;
            joints[i] = wrist + new Vector3(sign * (finger - 2) * 0.015f, 0,
                -0.045f - segment * 0.017f);
        }
        var rotation = _simulation == 5 && left
            ? N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, 1.2f) : N.Quaternion.Identity;
        return new(OpenXrHands.ToNumerics(wrist), rotation, PoseSource.Simulated);
    }

    private ArmPose ReadArm(bool left, HandPose hand, Vector3 head, Vector3 right)
    {
        if (!_simulated)
            return OpenXrHands.ReadArm(left, hand, head, right);
        if (hand.Source == PoseSource.Unavailable)
            return default;
        var elbow = StandingPosition + new Vector3(left ? -0.16f : 0.16f, _simulation == 6 ? 1.35f : 1.21f, -0.29f);
        return new(OpenXrHands.ToNumerics(elbow), PoseSource.Simulated);
    }

    private void DrawPlatform(PlatformPose? pose, PlatformState state, Color color)
    {
        _platform.Visible = pose.HasValue && state != PlatformState.Separated;
        if (!_platform.Visible || pose is not { } measured)
            return;
        var normal = OpenXrHands.ToGodot(measured.Normal);
        var forward = OpenXrHands.ToGodot(measured.Forward);
        var tangent = (forward - normal * forward.Dot(normal)).Normalized();
        _platform.Position = OpenXrHands.ToGodot(measured.Center) + normal * ContactSurface.PoseOffset;
        _platform.Basis = new Basis(tangent.Cross(normal), normal, -tangent);
        _platformMaterial.AlbedoColor = new Color(color, state == PlatformState.Unavailable ? 0.12f : 0.32f);
    }

    private bool ReadPinch(HandPose left, Vector3?[] leftJoints, HandPose right, Vector3?[] rightJoints)
    {
        static float? Distance(HandPose pose, Vector3?[] joints) =>
            pose.Source is PoseSource.Optical or PoseSource.RuntimeHand &&
            joints[(int)XRHandTracker.HandJoint.ThumbTip] is { } thumb &&
            joints[(int)XRHandTracker.HandJoint.IndexFingerTip] is { } index ? thumb.DistanceTo(index) : null;

        float? l = Distance(left, leftJoints), r = Distance(right, rightJoints);
        if (!l.HasValue && !r.HasValue)
        {
            _pinchArmed = false;
            return false;
        }
        if (l is not < 0.044f && r is not < 0.044f)
            _pinchArmed = true;
        if (!_pinchArmed || (l is not <= 0.026f && r is not <= 0.026f))
            return false;
        _pinchArmed = false;
        return true;
    }

    private void UpdateGaze(float seconds, bool pinch)
    {
        int hit = -1;
        for (int i = 0; i < _controls.Length; i++)
        {
            var label = _controls[i];
            if (!label.Visible)
                continue;
            var from = label.ToLocal(_head.GlobalPosition);
            var to = label.ToLocal(_head.GlobalPosition - _head.GlobalBasis.Z);
            if (MathF.Abs(to.Z - from.Z) < 0.0001f)
                continue;
            float distance = -from.Z / (to.Z - from.Z);
            var point = from.Lerp(to, distance);
            if (distance > 0 && MathF.Abs(point.X) < 0.22f && MathF.Abs(point.Y) < 0.095f)
                hit = i;
        }

        if (hit != _gazeTarget)
        {
            _gazeTarget = hit;
            _gazeTime = 0;
            _gazeActivated = false;
        }
        _gazeTime += seconds;
        if (hit >= 0 && !_gazeActivated && (pinch || _gazeTime >= 1.1f))
        {
            Activate(hit);
            _gazeActivated = true;
        }
        for (int i = 0; i < _controls.Length; i++)
            _controls[i].Modulate = i == hit ? new Color("ffd166") : new Color("77d6ff");
    }

    private void Activate(int index)
    {
        if (_menu == MenuPage.Home)
        {
            switch (index)
            {
                case 0: SetTraining(true); break;
                case 1: SetTraining(false, blocking: true); break;
                case 2: SetTraining(false); break;
                case 3: ShowMenu(MenuPage.Settings); break;
                case 4: ShowMenu(MenuPage.History); break;
                case 5: GetTree().Quit(); break;
            }
            return;
        }
        if (index == 5 && (_training || _blocking))
        {
            ToggleAutomatic();
            return;
        }
        if (_menu is MenuPage.Settings or MenuPage.History)
        {
            if (index == 2)
                ShowMenu(MenuPage.Home);
            else if (_menu == MenuPage.Settings)
            {
                if (index == 0)
                    _progress.CyclePreparation();
                if (index == 1)
                    _progress.ToggleSpeed();
                if (index == 3)
                    _frameTiming.Toggle(CalibrationStorage.DiagnosticPath("frame-timing.csv", _simulated), _simulated);
                if (index == 4)
                    _progress.CycleLevel();
                if (index == 5)
                    _progress.CycleAttempts();
                _refresh = 0.12f;
            }
            else if (index == 3 && _progress.History.Length > 0)
            {
                if (_confirmClear)
                    _progress.ClearHistory();
                _confirmClear = !_confirmClear;
                _refresh = 0.12f;
            }
            return;
        }
        if (index == 4 || (index == 2 && (_training || _blocking)))
        {
            ShowMenu(MenuPage.Home);
            return;
        }
        if (index == 2)
        {
            SetTraining(!_training && !_blocking);
            return;
        }
        if (index == 3)
        {
            _frameTiming.ResetWindow();
            if (_training)
                _drill.TogglePause();
            else if (_blocking)
                _block.TogglePause();
            else
                SetTraining(false, blocking: true);
            _refresh = 0.12f;
            return;
        }
        if (_training || _blocking)
        {
            if (index == 1)
            {
                StopAutomatic();
                ResetSeries(_progress.Attempts);
            }
            else if (index == 0 && _autoDelay <= 0 && !ExercisePaused)
            {
                if (CurrentSeries.Finished && !AttemptActive)
                    ResetSeries(_progress.Attempts);
                LaunchAttempt(_automatic ? AutoIntervalSeconds : _progress.PreparationSeconds);
            }
            return;
        }

        if (index == 1)
        {
            _logging = !_logging;
            _controls[1].Text = _logging ? "Лог: вкл." : "Лог: выкл.";
            return;
        }
        if (_capturing)
        {
            _capturing = false;
            _message = "Калибровка отменена";
            return;
        }
        _replace = _profiles.Length == 3;
        _capture.Reset();
        _capturing = true;
        _captureDelay = 0.7f;
        _message = "";
    }

    private void LaunchAttempt(float preparation)
    {
        if (!_simulated && !_focused)
            return;
        if (_blocking)
            _block.Start(HeadPosition.Y,
                _logging ? CalibrationStorage.DiagnosticPath("last-block.json", _simulated) : null,
                preparation, _progress.Fast || _progress.Level == 2);
        else if (_profiles.Length > 0)
            _drill.Serve(HeadPosition.Y, true,
                _logging ? CalibrationStorage.DiagnosticPath("last-serve.json", _simulated) : null,
                preparation, _progress.Fast);
    }

    private void ResetSeries(int attempts)
    {
        if (_blocking)
            _block.Reset();
        else
            _drill.Clear();
        CurrentSeries.Configure(attempts);
    }

    private void ToggleAutomatic()
    {
        if (_automatic)
        {
            StopAutomatic();
        }
        else if (!AttemptActive && (_blocking || _profiles.Length > 0) && (_simulated || _focused))
        {
            ResetSeries(TrainingSeries.Length);
            _automatic = true;
            _autoCompleted = 0;
            LaunchAttempt(AutoIntervalSeconds);
        }
        _refresh = 0.12f;
    }

    private void StopAutomatic()
    {
        _automatic = false;
        _autoDelay = 0;
    }

    private void UpdateAutomatic(float seconds)
    {
        if (!_automatic || ExercisePaused || (!_focused && !_simulated))
            return;
        if (CurrentSeries.Finished)
        {
            StopAutomatic();
            return;
        }
        if (CurrentSeries.Completed != _autoCompleted)
        {
            _autoCompleted = CurrentSeries.Completed;
            _autoDelay = AutoResultSeconds;
            return;
        }
        if (_autoDelay > 0 && (_autoDelay -= seconds) <= 0)
            LaunchAttempt(AutoIntervalSeconds - AutoResultSeconds);
    }

    private void SetTraining(bool enabled, bool blocking = false)
    {
        StopAutomatic();
        _frameTiming.ResetWindow();
        _menu = MenuPage.Exercise;
        _training = enabled;
        _blocking = blocking;
        _capturing = false;
        _capture.Reset();
        bool exercise = enabled || blocking;
        var origin = exercise ? StandingPosition : Vector3.Zero;
        _drill.SetActive(enabled, origin, _progress.Level, _progress.Attempts);
        _block.SetActive(blocking, origin, HeadPosition.Y, _progress.Attempts);
        _panel.Position = exercise ? origin + new Vector3(blocking ? -1.85f : -1.25f, 1.70f, -2.65f) :
            new Vector3(0, 1.52f, -2);
        _title.Text = blocking ? "VOLLEYLAB  /  БЛОК" : enabled ? "VOLLEYLAB  /  ПРИЁМ ПОДАЧИ" : "VOLLEYLAB  /  ДИАГНОСТИКА";
        _controls[0].Text = blocking ? "Пуск" : enabled ? "Подать" : "Калибровка";
        _controls[1].Text = exercise ? "Сброс серии" : (_logging ? "Лог: вкл." : "Лог: выкл.");
        _controls[2].Text = exercise ? "Меню" : "Приём";
        _controls[3].Visible = true;
        _controls[3].Text = exercise ? "Пауза" : "Блок";
        _controls[4].Visible = !exercise;
        _controls[5].Visible = exercise;
        _controls[5].Text = "Авто ×5";
        _controls[5].Position = new Vector3(0.65f, exercise ? -0.225f : -0.41f, 0.024f);
        _controls[4].Text = "Меню";
        _controls[0].Position = _controls[0].Position with { X = -0.75f };
        _controls[1].Position = _controls[1].Position with { X = -0.25f };
        _controls[2].Position = _controls[2].Position with { X = exercise ? 0.75f : 0.25f };
        _controls[3].Position = _controls[3].Position with { X = exercise ? 0.25f : 0.75f };
        for (int i = 0; i < 4; i++)
            _controls[i].Position = _controls[i].Position with { Y = -0.42f };
        _controls[0].Visible = _controls[1].Visible = true;
        _controls[4].Position = new Vector3(0.71f, 0.40f, 0.024f);
        _gazeTarget = -1;
        _refresh = 0.12f;
    }

    private void ShowMenu(MenuPage page)
    {
        SetTraining(false);
        _menu = page;
        _confirmClear = false;
        _title.Text = page switch
        {
            MenuPage.Settings => "VOLLEYLAB  /  НАСТРОЙКИ",
            MenuPage.History => "VOLLEYLAB  /  ИСТОРИЯ",
            _ => "VOLLEYLAB  /  ТРЕНИРОВКА"
        };
        _controls[0].Visible = _controls[1].Visible = page != MenuPage.History;
        _controls[3].Visible = page != MenuPage.History || _progress.History.Length > 0;
        _controls[4].Visible = _controls[5].Visible = page != MenuPage.History;
        _controls[0].Text = page == MenuPage.Home ? "Приём" : "Подготовка";
        _controls[1].Text = page == MenuPage.Home ? "Блок" : "Темп";
        _controls[2].Text = page == MenuPage.Home ? "Диагностика" : "Назад";
        _controls[3].Text = page switch { MenuPage.Settings => "Замер FPS", MenuPage.History => "Очистить", _ => "Настройки" };
        _controls[3].Position = new Vector3(-0.65f, -0.41f, 0.024f);
        _controls[4].Text = page == MenuPage.Settings ? "Уровень" : "История";
        _controls[4].Position = new Vector3(0, -0.41f, 0.024f);
        _controls[5].Text = page == MenuPage.Settings ? "Попытки" : "Выход";
        _controls[0].Position = new Vector3(-0.65f, -0.19f, 0.024f);
        _controls[1].Position = new Vector3(0, -0.19f, 0.024f);
        _controls[2].Position = new Vector3(page == MenuPage.History ? 0 : 0.65f,
            page == MenuPage.History ? -0.41f : -0.19f, 0.024f);
    }

    private void UpdateCapture(PlatformPose? pose, bool stable, float seconds)
    {
        if ((_captureDelay -= seconds) > 0)
            return;
        var profile = _capture.Add(pose, stable, seconds);
        if (profile is not { } complete)
            return;

        var next = _replace ? new[] { _profiles[1], _profiles[2], complete }
            : new Profile[_profiles.Length + 1];
        if (!_replace)
        {
            Array.Copy(_profiles, next, _profiles.Length);
            next[^1] = complete;
        }
        _profiles = next;
        _capturing = false;
        _message = CalibrationStorage.Save(next, _simulated)
            ? "Образец сохранён" : "Образец действует до выхода";
    }

    private void UpdateStatus(PlatformPose? p, PlatformState state, HandPose left, HandPose right,
        ArmPose leftArm, ArmPose rightArm, Color color)
    {
        if (_menu != MenuPage.Exercise)
        {
            _status.Modulate = new Color("dcf4ff");
            _status.Text = _menu switch
            {
                MenuPage.Settings => $"{TrainingProgress.LevelName(_progress.Level)} · {_progress.Attempts} попыток\n" +
                    $"Подготовка · {_progress.PreparationSeconds:0.##} с · Темп · {(_progress.Fast ? "быстрый" : "обычный")}\n{_frameTiming.Status}",
                MenuPage.History => HistoryText(),
                _ => _profiles.Length == 0 ? "Для приёма запишите образец в диагностике" : "Выберите упражнение"
            };
            return;
        }
        if (_blocking)
        {
            _status.Modulate = new Color("dcf4ff");
            ShowAutomaticControl(_block.StartLabel);
            _controls[3].Text = _block.Paused ? "Продолжить" : "Пауза";
            var log = _logging ? "\nЛог вкл." : "";
            string measure = _block.SeriesReaction is { } reaction ? $"Реакция в серии · {reaction * 1000:F0} мс" : "Блок с места · без прыжка";
            _status.Text = $"{measure}\n{_block.Status}\n{_block.PoseStatus}\n{_block.SeriesStatus}{log}";
            return;
        }
        string mode = _simulated ? "СИМУЛЯЦИЯ | 1–6 позы · C захват · T площадка" :
            GetViewport().UseXR ? (_focused ? "OPENXR | наведите голову и сведите два пальца" : "OPENXR | сессия без фокуса") :
            "OPENXR недоступен | запустите с --simulate";
        string label = state switch
        {
            PlatformState.Recognized => "Платформа распознана", PlatformState.Adjust => "Скорректируйте положение",
            PlatformState.Separated => "Руки разъединены", _ => "Отслеживание недоступно"
        };
        if (_training)
        {
            string hint = _profiles.Length == 0 ? "Сначала запишите образец в диагностике" : _drill.Status;
            string target = _progress.Level == 0 ? "Цель · бирюзовое кольцо" : TrainingProgress.LevelName(_progress.Level);
            if (_logging)
                target += " · Лог вкл.";
            ShowAutomaticControl(_drill.ServeLabel);
            _controls[3].Text = _drill.Paused ? "Продолжить" : "Пауза";
            _status.Modulate = color;
            _status.Text = $"{(_simulated ? "СИМУЛЯЦИЯ" : "ОСТАВАЙТЕСЬ НА МЕСТЕ")}\n{hint}\n{label}\n{_drill.SeriesStatus}\n{target}";
            return;
        }

        float? distance = left.Source != PoseSource.Unavailable && right.Source != PoseSource.Unavailable
            ? N.Vector3.Distance(left.Wrist, right.Wrist) : null;
        string metrics = (distance is { } gap ? $"Запястья {gap * 100:F1} см" : "Запястья —") +
            (p is { } measured ? $"   Наклон {Mathf.RadToDeg(measured.Pitch):F0}°" : "   Наклон —");
        string capture = _capturing
            ? $"Удерживайте платформу  {_capture.Progress:P0}" : $"Образцы {_profiles.Length}/3   {_message}";
        _status.Modulate = color;
        _status.Text = $"{mode}\n{label}\n{metrics}\n" +
            $"Руки: {SourceLabel(left.Source)} / {SourceLabel(right.Source)}\n" +
            $"Локти: {SourceLabel(leftArm.Source)} / {SourceLabel(rightArm.Source)}\n{capture}";
    }

    private void ShowAutomaticControl(string manualLabel)
    {
        _controls[0].Text = manualLabel;
        _controls[0].Visible = !_automatic || _autoDelay <= 0;
        _controls[5].Visible = _automatic || !AttemptActive;
        _controls[5].Text = _automatic ? "Авто выкл." : "Авто ×5";
    }

    private string HistoryText()
    {
        var history = _progress.History;
        _controls[3].Visible = history.Length > 0;
        _controls[3].Text = _confirmClear ? "Подтвердить" : "Очистить";
        if (_confirmClear)
            return "Очистить все результаты тренировок?";
        if (history.Length == 0)
            return "Завершите серию, чтобы увидеть результат";

        var lines = new System.Text.StringBuilder();
        for (int i = history.Length - 1; i >= 0; i--)
        {
            var entry = history[i];
            var date = entry.Date is { } recordedAt ? $"{recordedAt:dd.MM}  " : "";
            var level = entry.Level is { } difficulty ? $" · {TrainingProgress.LevelName(difficulty).ToLowerInvariant()}" : "";
            var attempts = entry.Attempts;
            string result = entry.Block
                ? $"Блок · касания {entry.Contacts}/{attempts} · за сетку {entry.Successes}/{attempts}"
                : $"Приём · принято {entry.Contacts}/{attempts} · в цель {entry.Successes}/{attempts}";
            lines.AppendLine($"{date}{result} ({(double)entry.Successes / attempts:P0}){level}");
            if (i == history.Length - 1 && entry.Reaction is > 0 and <= 2)
                lines.AppendLine($"Реакция в последней серии · {entry.Reaction * 1000:F0} мс");
        }
        return lines.ToString().TrimEnd();
    }

    private static string SourceLabel(PoseSource source) => source switch
    {
        PoseSource.Optical => "Оптика", PoseSource.Controller => "Контроллер",
        PoseSource.RuntimeHand => "XR руки (тип неизвестен)",
        PoseSource.RuntimeBody => "XR тело", PoseSource.Estimated => "Оценка",
        PoseSource.Simulated => "Симуляция", _ => "Нет данных"
    };

    private void WriteLog(PlatformState state, PoseSource left, PoseSource right, PoseSource leftArm, PoseSource rightArm)
    {
        var path = CalibrationStorage.DiagnosticPath("tracking-summary.log", _simulated);
        var mode = FileAccess.FileExists(path) ? FileAccess.ModeFlags.ReadWrite : FileAccess.ModeFlags.Write;
        using var file = FileAccess.Open(path, mode);
        if (file is null || file.GetLength() >= 262144)
        {
            _logging = false;
            if (_menu == MenuPage.Exercise && !_training && !_blocking) _controls[1].Text = "Лог: выкл.";
            _message = "Лог недоступен или заполнен";
            return;
        }
        file.SeekEnd();
        file.StoreLine($"{DateTimeOffset.Now:O}\t{(_simulated ? "SIM" : "XR")}\t{state}\t{left}\t{right}\t{leftArm}\t{rightArm}");
    }
}
