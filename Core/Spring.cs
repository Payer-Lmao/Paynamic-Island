using System;

namespace Paynamic.Core;

/// <summary>
/// Pegas teredam yang dihitung dengan solusi eksak (bukan integrasi langkah kecil), jadi geraknya sama persis
/// di 60, 120, atau 144 Hz dan tidak meledak kalau ada frame yang terlambat. Kecepatan dipertahankan saat target
/// berubah di tengah jalan, sehingga gerakan yang disela tetap mengalir.
/// </summary>
public sealed class Spring
{
    public double Value;
    public double Target;
    public double Velocity;
    public double Stiffness;
    public double Damping;
    readonly double _eps;

    public Spring(double value, double stiffness = 300, double damping = 27, double eps = 0.04)
    {
        Value = Target = value;
        Stiffness = stiffness;
        Damping = damping;
        _eps = eps;
    }

    public bool IsSettled => Math.Abs(Target - Value) < _eps && Math.Abs(Velocity) < _eps * 12;

    /// <summary>Atur rasa pegas: kekakuan dan rasio redaman (1 = berhenti tanpa memantul, di bawah 1 = membal).</summary>
    public void Tune(double stiffness, double ratio)
    {
        Stiffness = stiffness;
        Damping = 2 * ratio * Math.Sqrt(stiffness);
    }

    public void Snap(double value) { Value = Target = value; Velocity = 0; }

    public void Step(double dt)
    {
        if (dt <= 0) return;
        if (IsSettled) { Value = Target; Velocity = 0; return; }

        double w = Math.Sqrt(Stiffness), z = Damping / (2 * w);
        double x = Value - Target, v = Velocity;

        if (z < 0.9995)
        {
            double wd = w * Math.Sqrt(1 - z * z), a = z * w;
            double b = (v + a * x) / wd, e = Math.Exp(-a * dt), c = Math.Cos(wd * dt), s = Math.Sin(wd * dt);
            Value = Target + e * (x * c + b * s);
            Velocity = e * ((b * wd - a * x) * c - (x * wd + a * b) * s);
        }
        else if (z <= 1.0005)
        {
            double b = v + w * x, e = Math.Exp(-w * dt);
            Value = Target + (x + b * dt) * e;
            Velocity = (b - w * (x + b * dt)) * e;
        }
        else
        {
            double q = w * Math.Sqrt(z * z - 1), r1 = -z * w + q, r2 = -z * w - q;
            double c2 = (v - r1 * x) / (r2 - r1), c1 = x - c2;
            double e1 = c1 * Math.Exp(r1 * dt), e2 = c2 * Math.Exp(r2 * dt);
            Value = Target + e1 + e2;
            Velocity = r1 * e1 + r2 * e2;
        }

        if (IsSettled) { Value = Target; Velocity = 0; }
    }
}

/// <summary>Nilai 0..1 yang memudar halus, dengan laju masuk dan keluar yang berbeda.</summary>
public struct Fade
{
    public double V, T;

    /// <summary>true selama masih bergerak.</summary>
    public bool Step(double dt, double inRate, double outRate)
    {
        double d = T - V;
        if (Math.Abs(d) < 0.004) { V = T; return false; }
        V += d * (1 - Math.Exp(-dt * (d > 0 ? inRate : outRate)));
        return true;
    }

    public void Snap(double v) { V = T = v; }
}

public static class Curve
{
    /// <summary>Peralihan halus 0..1 ketika x bergerak dari a ke b.</summary>
    public static double Smooth(double x, double a, double b)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
