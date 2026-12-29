using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Paynamic.Core;

/// <summary>
/// Kalkulator kecil dengan parser sendiri: + - * / ^ kurung, persen (200 + 10% = 220), dan angka bergaya
/// Indonesia (1.500,25) maupun Inggris (1,500.25).
/// </summary>
public static class MathEval
{
    static readonly Regex Allowed = new(@"^[0-9+\-*/().,%^x\u00D7\u00F7:\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex HasOp = new(@"[\d)%]\s*[+\-*/^x\u00D7\u00F7:]\s*[\d(+\-.]|\d\s*%", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // tanggal dan jam seperti 2026-12-29 atau 14:00-15:00 bukan hitungan
    static readonly Regex NotMath = new(@"^\s*(\d{4}-\d{1,2}-\d{1,2}|\d{1,2}:\d{2}(\s*-\s*\d{1,2}:\d{2})?|0\d{2,3}[- ]\d{3,}[- \d]*)\s*$", RegexOptions.Compiled);

    public static bool TryEval(string input, out string result)
    {
        result = "";
        if (!TryValue(input, out double d)) return false;
        double r = Math.Round(d);
        result = Math.Abs(d - r) < 1e-9 && Math.Abs(d) < 1e15
            ? r.ToString("#,0", Local.Id)
            : d.ToString(Math.Abs(d) >= 1e15 || (d != 0 && Math.Abs(d) < 1e-6) ? "G10" : "#,0.##########", Local.Id);
        return true;
    }

    public static bool TryValue(string input, out double value)
    {
        value = 0;
        input = (input ?? "").Trim().TrimStart('=').TrimEnd('=').Trim();
        if (input.Length < 2 || input.Length > 200 || !Allowed.IsMatch(input) || !HasOp.IsMatch(input) || NotMath.IsMatch(input)) return false;
        try
        {
            var p = new Parser(input);
            value = p.Run();
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
        catch (FormatException) { return false; }
    }

    ref struct Parser
    {
        readonly string _s;
        int _i;
        public Parser(string s) { _s = s; _i = 0; }

        public double Run()
        {
            double v = Sum(0);
            Skip();
            if (_i < _s.Length) throw new FormatException();
            return v;
        }

        void Skip() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        char Peek() { Skip(); return _i < _s.Length ? char.ToLowerInvariant(_s[_i]) : '\0'; }

        double Sum(int depth)
        {
            if (depth > 40) throw new FormatException();
            double v = Term(depth, out bool pct);
            if (pct) v /= 100;
            while (true)
            {
                char c = Peek();
                if (c != '+' && c != '-') return v;
                _i++;
                double t = Term(depth, out bool p);
                if (p) t = v * t / 100;                       // 200 + 10% berarti 10% dari 200
                v = c == '+' ? v + t : v - t;
            }
        }

        double Term(int depth, out bool percent)
        {
            double v = Power(depth, out percent);
            while (true)
            {
                char c = Peek();
                bool mul = c is '*' or 'x' or '\u00D7', div = c is '/' or ':' or '\u00F7';
                if (!mul && !div) return v;
                _i++;
                if (percent) { v /= 100; percent = false; }
                double t = Power(depth, out bool p);
                if (p) t /= 100;
                v = mul ? v * t : v / t;
            }
        }

        double Power(int depth, out bool percent)
        {
            double v = Unary(depth, out percent);
            if (Peek() != '^') return v;
            _i++;
            if (percent) { v /= 100; percent = false; }
            double e = Power(depth + 1, out bool p);
            return Math.Pow(v, p ? e / 100 : e);
        }

        double Unary(int depth, out bool percent)
        {
            if (depth > 40) throw new FormatException();
            char c = Peek();
            if (c == '-' || c == '+')
            {
                _i++;
                double u = Power(depth + 1, out percent);     // -2^2 = -4 seperti kalkulator ilmiah
                return c == '-' ? -u : u;
            }
            double v;
            if (c == '(')
            {
                _i++;
                v = Sum(depth + 1);
                if (Peek() != ')') throw new FormatException();
                _i++;
            }
            else
            {
                int a = _i;
                while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.' || _s[_i] == ',')) _i++;
                if (_i == a || !QuickAnswer.TryNumber(_s.Substring(a, _i - a), out v)) throw new FormatException();
            }
            percent = Peek() == '%';
            if (percent) _i++;
            return v;
        }
    }
}
