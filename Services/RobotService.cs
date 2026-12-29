using System;
using System.Diagnostics;
using System.Windows.Threading;
using Paynamic.Core;
using Forms = System.Windows.Forms;

namespace Paynamic.Services;

/// <summary>Pemilik muka robot: state, otak, pemantau input, dan timer adaptif (250 ms saat diam, 33 ms saat bergerak).</summary>
public sealed class RobotService : IDisposable
{
    public FaceState Face { get; } = new();
    public RobotBrain Brain { get; }
    public bool Enabled { get; private set; }
    public event Action? Frame;

    readonly DispatcherTimer _timer;
    readonly Stopwatch _sw = Stopwatch.StartNew();
    InputMonitor? _input;
    double _last;
    int _cx = int.MinValue, _cy;

    public RobotService()
    {
        Brain = new RobotBrain(Face, 0);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Pump();
    }

    public double Now => _sw.Elapsed.TotalSeconds;

    public void ApplySettings(AppSettings s)
    {
        Face.Led = LedColors.Get(s.RobotLed);
        Face.Hat = s.HatKind;
        Face.Glasses = s.RobotGlasses;
        Face.Touch();

        Brain.Opt.Sleepy = s.RobotSleepy;
        Brain.Opt.FollowCursor = s.RobotFollowCursor;
        Brain.Opt.RandomCute = s.RobotCute;
        Brain.Opt.React = s.RobotReactKeys;

        if (s.RobotEnabled && !Enabled)
        {
            Enabled = true;
            _last = Now;
            _timer.Start();
        }
        else if (!s.RobotEnabled && Enabled)
        {
            Enabled = false;
            _timer.Stop();
        }

        bool hooks = s.RobotEnabled && s.RobotReactKeys;
        if (hooks && _input == null)
        {
            _input = new InputMonitor(System.Windows.Application.Current.Dispatcher);
            _input.CopyPressed += () => { Brain.OnCopy(Now); Pump(); };
            _input.PastePressed += () => { Brain.OnPaste(Now); Pump(); };
            _input.ScreenshotPressed += () => { Brain.OnScreenshot(Now); Pump(); };
            _input.Start();
        }
        else if (!hooks && _input != null)
        {
            _input.Dispose();
            _input = null;
        }

        if (Enabled) Pump(); else Frame?.Invoke();
    }

    /// <summary>Tampilkan ekspresi sementara (dari kejadian aplikasi).</summary>
    public void Say(Emo e, double seconds)
    {
        if (!Enabled) return;
        Brain.Say(Now, e, seconds);
        Pump();
    }

    public void Release() { if (!Enabled) return; Brain.Release(); Pump(); }
    public void Talk(bool on) { Face.SetTalking(on); if (Enabled) Pump(); }

    public void Pump()
    {
        if (!Enabled) return;
        double now = Now;
        double dt = Math.Clamp(now - _last, 0.001, 0.25);
        _last = now;

        PollInput(now);
        Brain.Tick(now, DateTime.Now);
        if (Face.Update(dt)) Frame?.Invoke();

        double ms = Face.SuggestedIntervalMs;
        if (Math.Abs(_timer.Interval.TotalMilliseconds - ms) > 1) _timer.Interval = TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>Senam mata bersama robot.</summary>
    public void Exercise(double seconds) { if (!Enabled) return; Brain.Exercise(Now, seconds); Pump(); }
    public void StopExercise() { if (Enabled) Brain.StopExercise(); }

    void PollInput(double now)
    {
        // bit rendah = pernah ditekan sejak pemeriksaan terakhir, jadi klik tetap terhitung tanpa hook
        if (Brain.Opt.React && ((Native.GetAsyncKeyState(0x01) & 1) != 0 || (Native.GetAsyncKeyState(0x02) & 1) != 0)) Brain.OnClick(now);

        bool moved = false;
        if (Native.GetCursorPos(out var p))
        {
            moved = p.X != _cx || p.Y != _cy;
            if (moved)
            {
                _cx = p.X; _cy = p.Y;
                var scr = Forms.Screen.PrimaryScreen;
                if (scr != null)
                {
                    var b = scr.Bounds;
                    double gx = Math.Clamp((p.X - (b.Left + b.Width / 2.0)) / (b.Width * 0.35), -1, 1) * 3.0;
                    double gy = Math.Clamp((p.Y - b.Top) / (b.Height * 0.6), 0, 1) * 1.6 - 0.4;
                    Brain.CursorGaze(gx, gy);
                }
            }
        }

        uint idle = Native.IdleMs();
        if (idle < 700) Brain.Activity(now - idle / 1000.0, moved);
    }

    public void Dispose()
    {
        _timer.Stop();
        _input?.Dispose();
        _input = null;
    }
}
