using System;
using System.Collections.Generic;

namespace Paynamic.Core;

public sealed class BrainOptions
{
    public bool Sleepy = true;        // ngantuk lalu tidur kalau tidak ada aktivitas
    public bool FollowCursor = true;  // mata mengikuti kursor
    public bool RandomCute = true;    // sesekali memunculkan wajah lucu
    public bool React = true;         // bereaksi pada copy / paste / screenshot
    public bool RandomGaze = true;    // mata melirik acak
}

/// <summary>
/// Kepribadian robot. Murni logika waktu: semua dipicu lewat Tick(now, jam lokal) dan event input,
/// jadi bisa diuji tanpa UI.
/// </summary>
public sealed class RobotBrain
{
    enum State { Awake, Sleepy, Sleeping }

    readonly FaceState _face;
    readonly Random _rng;
    public BrainOptions Opt { get; } = new();

    State _state = State.Awake;
    double _lastActivity, _lastMove = -999;
    bool _overrideOn; double _overrideUntil;
    double _nextBlink, _nextGaze, _nextCute, _nextYawn, _pendingBlink = -1, _confusedCooldown;
    readonly Queue<double> _clicks = new();

    static readonly Emo[] CuteSet = { Emo.Happy, Emo.Uwu, Emo.Cat, Emo.Blush, Emo.Squint, Emo.Love, Emo.Excited };

    public RobotBrain(FaceState face, double now = 0, int? seed = null)
    {
        _face = face;
        _rng = seed.HasValue ? new Random(seed.Value) : new Random();
        _lastActivity = now;
        _nextBlink = now + 2;
        _nextGaze = now + 1.5;
        _nextCute = now + 40 + _rng.NextDouble() * 50;
        _nextYawn = now + 45 + _rng.NextDouble() * 60;
    }

    double _exFrom = -1, _exUntil = -1;

    /// <summary>Senam mata: robot melirik ke segala arah selama beberapa detik untuk diikuti.</summary>
    public void Exercise(double now, double seconds)
    {
        if (_state != State.Awake) { _state = State.Awake; _lastActivity = now; }
        _overrideOn = false; _face.Set(Emo.Neutral);
        _exFrom = now; _exUntil = now + seconds;
    }

    public void StopExercise() => _exUntil = -1;

    public bool IsAsleep => _state == State.Sleeping;
    public bool IsOverridden => _overrideOn;

    Emo Base => _state switch { State.Sleeping => Emo.Sleeping, State.Sleepy => Emo.Sleepy, _ => Emo.Neutral };

    /// <summary>Tampilkan ekspresi sementara lalu kembali ke dasar.</summary>
    public void Play(double now, Emo e, double seconds, bool flash = false)
    {
        _overrideOn = true;
        _overrideUntil = now + seconds;
        _face.Set(e);
        if (flash) _face.Flash();
    }

    /// <summary>Lepas ekspresi sementara dan kembali ke ekspresi dasar.</summary>
    public void Release()
    {
        _overrideOn = false;
        _face.Set(Base);
    }

    public void Activity(double now, bool mouse)
    {
        _lastActivity = now;
        if (mouse) _lastMove = now;

        if (_state != State.Awake)
        {
            // baru bangun: jangan langsung memunculkan wajah lucu/menguap
            _nextCute = now + 30 + _rng.NextDouble() * 40;
            _nextYawn = now + 40 + _rng.NextDouble() * 40;
        }

        if (_state == State.Sleeping)
        {
            _state = State.Awake;
            Play(now, Emo.Startled, mouse ? 1.3 : 0.8);   // kaget lalu bangun
        }
        else if (_state == State.Sleepy)
        {
            _state = State.Awake;
            _overrideOn = false;
            _face.Set(Emo.Neutral);
            _face.Blink();
        }
    }

    public void OnCopy(double now) { if (!Opt.React) return; Activity(now, false); Play(now, Emo.Copy, 1.5); }
    public void OnPaste(double now) { if (!Opt.React) return; Activity(now, false); Play(now, Emo.Paste, 1.5); }
    public void OnScreenshot(double now) { if (!Opt.React) return; Activity(now, false); Play(now, Emo.Snap, 1.4, flash: true); }
    public void OnKey(double now) => Activity(now, false);

    public void OnClick(double now)
    {
        Activity(now, true);
        _clicks.Enqueue(now);
        while (_clicks.Count > 0 && now - _clicks.Peek() > 2.5) _clicks.Dequeue();
        if (_clicks.Count >= 6 && now >= _confusedCooldown)
        {
            _clicks.Clear();
            _confusedCooldown = now + 8;
            Play(now, Emo.Confused, 2.4);
        }
    }

    /// <summary>Kejadian dari aplikasi (charger dicolok, alarm, minum, dll).</summary>
    public void Say(double now, Emo e, double seconds)
    {
        if (_state == State.Sleeping) { _state = State.Awake; _lastActivity = now; }
        Play(now, e, seconds);
    }

    /// <summary>Arahkan mata ke kursor (dipanggil host saat kursor baru bergerak).</summary>
    public void CursorGaze(double gx, double gy) { if (Opt.FollowCursor && _exUntil < 0) _face.LookAt(gx, gy); }

    public bool CursorRecentlyMoved(double now) => Opt.FollowCursor && now - _lastMove < 2.5;

    public void Tick(double now, DateTime local)
    {
        bool night = local.Hour >= 23 || local.Hour < 5;

        if (_exUntil >= 0)
        {
            if (now >= _exUntil) { _exUntil = -1; Play(now, Emo.Happy, 2); }
            else
            {
                _lastActivity = now;
                int step = (int)((now - _exFrom) / 1.7);
                var (gx, gy) = (step % 6) switch { 0 => (-3.0, 0.0), 1 => (3.0, 0.0), 2 => (0.0, -1.5), 3 => (0.0, 1.5), 4 => (-3.0, -1.2), _ => (3.0, 1.2) };
                _face.LookAt(gx, gy);
                return;
            }
        }

        if (Opt.Sleepy)
        {
            double idle = now - _lastActivity;
            double sleepyAt = night ? 75 : 150, sleepAt = night ? 150 : 270;
            if (_state != State.Sleeping && idle >= sleepAt)
            {
                _state = State.Sleeping; _overrideOn = false; _face.Set(Emo.Sleeping);
            }
            else if (_state == State.Awake && idle >= sleepyAt)
            {
                _state = State.Sleepy; _overrideOn = false; _face.Set(Emo.Sleepy);
            }
        }
        else if (_state != State.Awake)
        {
            _state = State.Awake; _overrideOn = false; _face.Set(Emo.Neutral);
        }

        if (_overrideOn && now >= _overrideUntil) { _overrideOn = false; _face.Set(Base); }
        bool free = !_overrideOn;

        if (_state != State.Sleeping)
        {
            if (now >= _nextBlink)
            {
                _face.Blink();
                if (_rng.NextDouble() < 0.2) _pendingBlink = now + 0.28;
                _nextBlink = now + 2.2 + _rng.NextDouble() * 3.8;
            }
            if (_pendingBlink >= 0 && now >= _pendingBlink) { _face.Blink(); _pendingBlink = -1; }
        }

        if (_state == State.Awake && Opt.RandomGaze && !CursorRecentlyMoved(now) && now >= _nextGaze)
        {
            double r = _rng.NextDouble();
            if (r < 0.38) _face.LookAt(0, 0);
            else _face.LookAt((_rng.NextDouble() * 2 - 1) * 2.6, (_rng.NextDouble() * 2 - 1) * 0.9);
            _nextGaze = now + 1.2 + _rng.NextDouble() * 2.6;
        }

        if (free && Opt.Sleepy && night && _state != State.Sleeping && now >= _nextYawn)
        {
            Play(now, Emo.Yawn, 2.2);
            _nextYawn = now + 40 + _rng.NextDouble() * 60;
        }

        if (free && _state == State.Awake && Opt.RandomCute && now >= _nextCute)
        {
            Play(now, CuteSet[_rng.Next(CuteSet.Length)], 2.4);
            _nextCute = now + 45 + _rng.NextDouble() * 70;
        }
    }
}
