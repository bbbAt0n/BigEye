// Big Eye mascot. Copyright (c) 2026 bbbAt0n. All rights reserved.
// NOT covered by the MIT License: see MASCOT-LICENSE.md. Do not reuse outside Big Eye.

using System.Numerics;

namespace HardwareOverlay.Controls;

/// <summary>
/// Draws the mascot as shaded pixel art. The body is a handful of simple 3D shapes (ellipsoids and
/// tapered capsules) seen straight on; every pixel finds the front-most surface, gets a surface normal,
/// and is lit (key light from the upper left, a wet specular shine, a cool rim light). The light level is
/// then reduced to a 7-tone palette with ordered dithering, so it keeps a pixel-art look.
///
/// The head is a solid of revolution (round in plan view), so it can turn: the ridge, eyes and veins are
/// painted in the head's own coordinates (u around the skull, v down it) and slide around as it yaws.
///
/// One frame is ~2,900 pixels x ~25 shapes: well under a millisecond.
/// </summary>
internal sealed class MascotRenderer
{
    public const int Width = 44;
    public const int Height = 66;

    // ---- layout, in pixels
    private const float Cx = 22f;
    private const float HeadCy = 14f;      // head spans y 4 .. 25
    private const float HeadUp = 10f;      // crown above centre
    private const float HeadDown = 11f;    // chin below centre
    private const float HeadR = 9f;        // widest radius

    private const float RidgeHalf = 1.0f;  // half-width of the flat top of the ridge
    private const float RidgeRamp = 0.55f;
    private const float RidgeHeight = 1.5f;

    private const float EyeRound = 2.2f;   // radius of the round end of each teardrop

    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-0.55f, -0.65f, 0.75f));
    private static readonly Vector3 HalfVector = Vector3.Normalize(Light + Vector3.UnitZ);

    // ---- palette (ARGB)
    private static readonly uint[] SkinRamp =
    {
        0xFF4B5866, 0xFF6B7B8C, 0xFF8D9EAF, 0xFFAFBECB, 0xFFCDD9E2, 0xFFE5EDF2, 0xFFF7FAFC
    };
    private static readonly uint[] EyeRamp = { 0xFF030405, 0xFF0C1015, 0xFF1C232C };
    private const uint Shine = 0xFFFFFFFF;
    private const uint EyeGlint = 0xFFE8F2FF;
    private const uint OutlineColor = 0xFF2B3540;
    private const uint VeinBlue = 0xFF6F96D8;
    private const uint VeinRed = 0xFFFF4D63;
    private const uint FlushColor = 0xFFF5C6CE;
    private const uint ShadowColor = 0x59000000;
    private const uint SweatLight = 0xFFCFEFFF;
    private const uint SweatDark = 0xFF5FAEE6;
    private const uint SnoreColor = 0xE6FFFFFF;

    private static readonly float[] Bayer =
    {
        0, 8, 2, 10,
        12, 4, 14, 6,
        3, 11, 1, 9,
        15, 7, 13, 5
    };

    private static readonly float[] Sides = { -1f, 1f };

    private static readonly string[] BigZ = { "xxxx", "..x.", ".x..", "xxxx" };
    private static readonly string[] SmallZ = { "xxx", ".x.", "xxx" };

    // Veins painted on the head, in head coordinates (u around, v down), left side; mirrored for the right.
    private static readonly Vector2[][] HeadVeins =
    {
        // A forked vein on each temple, behind the eye.
        new[] { new Vector2(-8.4f, -6.6f), new Vector2(-7.2f, -4.6f), new Vector2(-8.0f, -2.9f) },
        new[] { new Vector2(-7.2f, -4.6f), new Vector2(-5.6f, -4.2f) },
    };

    // Veins on the chest, relative to the chest centre, left side; mirrored for the right.
    private static readonly Vector2[][] ChestVeins =
    {
        new[] { new Vector2(-2.6f, -3.2f), new Vector2(-1.9f, -0.4f), new Vector2(-2.7f, 2.2f) },
    };

    private enum Kind : byte { Ellipsoid, Capsule }

    private struct Shape
    {
        public Kind Kind;
        public Vector3 A, B;      // centre (ellipsoid) or segment ends (capsule)
        public Vector3 Radii;     // ellipsoid radii
        public float R0, R1;      // capsule radius at A and at B
    }

    private readonly List<Shape> _shapes = new(32);
    private readonly float[] _z = new float[Width * Height];
    private readonly bool[] _filled = new bool[Width * Height];
    private float _chestCy;

    /// <summary>Renders one frame into <paramref name="pixels"/> (BGRA, straight alpha, Width x Height).</summary>
    public void Render(in MascotPose pose, uint[] pixels)
    {
        Array.Clear(pixels);
        Array.Clear(_filled);
        BuildBody(pose);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                float px = x + 0.5f, py = y + 0.5f;

                float bestZ = float.NegativeInfinity;
                Vector3 normal = default;
                foreach (var shape in _shapes)
                {
                    if (Surface(shape, px, py, out float z, out var n) && z > bestZ)
                    {
                        bestZ = z;
                        normal = n;
                    }
                }

                uint color;
                if (HeadSurface(pose, px, py, out float headZ) && headZ > bestZ)
                {
                    bestZ = headZ;
                    color = ShadeHead(pose, px, py, x, y);
                }
                else if (bestZ > float.NegativeInfinity)
                {
                    color = ShadeSkin(normal, x, y, pose.Heat);
                    if (OnChestVein(px, py, pose))
                        color = Vein(color, pose.Heat);
                }
                else
                {
                    continue;
                }

                pixels[i] = color;
                _z[i] = bestZ;
                _filled[i] = true;
            }
        }

        ContactShadows(pixels);
        Outline(pixels);
        GroundShadow(pose, pixels);
        Particles(pose, pixels);
    }

    // ================================================================ body

    private void BuildBody(in MascotPose p)
    {
        _shapes.Clear();
        float bx = Cx + p.BodyDx;
        float breath = p.Breath;
        _chestCy = 34.5f - 0.15f * breath;

        // Neck, lean chest and pelvis. The chest swells a little when breathing in.
        AddCapsule(new(bx, 24f, -0.5f), new(bx, 29.5f, -0.3f), 1.5f, 1.6f);
        AddEllipsoid(new(bx, _chestCy, 0f), new(5.8f, 6.4f * (1 + 0.02f * breath), 3.6f * (1 + 0.07f * breath)));
        AddEllipsoid(new(bx, 43f, -0.2f), new(4.3f, 3.9f, 3.1f));

        // Short, thin legs and big three-toed feet, turned slightly outward.
        foreach (float side in Sides)
        {
            float hipX = bx + side * 2.4f;
            var hip = new Vector3(hipX, 45f, 0f);
            var knee = new Vector3(hipX + side * 0.2f, 53.5f, 0.4f);
            var ankle = new Vector3(hipX + side * 0.4f, 60f, 0.2f);
            AddCapsule(hip, knee, 1.75f, 1.5f);
            AddCapsule(knee, ankle, 1.5f, 1.3f);

            // Foot body, then three toes splayed in front of it (they sit nearer the viewer than the foot).
            float fx = hipX + side * 1.6f;
            AddEllipsoid(new(fx, 62.0f, 0.8f), new(3.2f, 1.5f, 2.4f));
            AddEllipsoid(new(fx + side * 2.7f, 63.4f, 3.6f), new(1.15f, 1.0f, 1.1f));
            AddEllipsoid(new(fx + side * 0.2f, 63.7f, 4.2f), new(1.15f, 1.0f, 1.1f));
            AddEllipsoid(new(fx - side * 2.3f, 63.4f, 3.8f), new(1.1f, 0.95f, 1.1f));
        }

        // Long arms: fingertips reach the knees when hanging.
        AddArm(p, -1f, p.LeftUpper, p.LeftFore);
        AddArm(p, 1f, p.RightUpper, p.RightFore);
    }

    private void AddArm(in MascotPose p, float side, float upper, float fore)
    {
        var shoulder = new Vector3(Cx + p.BodyDx + side * 5.2f, 30.6f - 0.35f * p.Breath, 0f);
        var upperDir = new Vector3(side * MathF.Sin(upper), MathF.Cos(upper), 0.08f);
        var elbow = shoulder + upperDir * 9.5f;
        var foreDir = new Vector3(side * MathF.Sin(fore), MathF.Cos(fore), 0.07f);
        var wrist = elbow + foreDir * 8.4f;

        AddCapsule(shoulder, elbow, 1.6f, 1.4f);
        AddCapsule(elbow, wrist, 1.4f, 1.2f);

        var palm = wrist + foreDir * 1.4f;
        AddEllipsoid(palm, new(1.55f, 1.65f, 1.15f));

        // Three long fingers, fanned out a little.
        ReadOnlySpan<float> spread = stackalloc float[] { -0.38f, 0f, 0.38f };
        ReadOnlySpan<float> length = stackalloc float[] { 3.9f, 4.6f, 3.9f };
        for (int f = 0; f < 3; f++)
        {
            float a = fore + spread[f] * side;
            var dir = new Vector3(side * MathF.Sin(a), MathF.Cos(a), 0.05f);
            var start = palm + dir * 0.9f;
            AddCapsule(start, start + dir * length[f], 0.72f, 0.6f);
        }
    }

    private void AddEllipsoid(Vector3 centre, Vector3 radii) =>
        _shapes.Add(new Shape { Kind = Kind.Ellipsoid, A = centre, Radii = radii });

    private void AddCapsule(Vector3 a, Vector3 b, float r0, float r1) =>
        _shapes.Add(new Shape { Kind = Kind.Capsule, A = a, B = b, R0 = r0, R1 = r1 });

    /// <summary>Front-most point of a shape along the view ray through (x, y), and its normal.</summary>
    private static bool Surface(in Shape s, float x, float y, out float z, out Vector3 normal)
    {
        if (s.Kind == Kind.Ellipsoid)
        {
            float dx = x - s.A.X, dy = y - s.A.Y;
            float q = 1 - dx * dx / (s.Radii.X * s.Radii.X) - dy * dy / (s.Radii.Y * s.Radii.Y);
            if (q <= 0)
            {
                z = 0;
                normal = default;
                return false;
            }
            float dz = s.Radii.Z * MathF.Sqrt(q);
            z = s.A.Z + dz;
            normal = Vector3.Normalize(new Vector3(
                dx / (s.Radii.X * s.Radii.X), dy / (s.Radii.Y * s.Radii.Y), dz / (s.Radii.Z * s.Radii.Z)));
            return true;
        }
        else
        {
            var a = new Vector2(s.A.X, s.A.Y);
            var ab = new Vector2(s.B.X - s.A.X, s.B.Y - s.A.Y);
            float len2 = Vector2.Dot(ab, ab);
            float t = len2 > 1e-5f ? Math.Clamp(Vector2.Dot(new Vector2(x, y) - a, ab) / len2, 0, 1) : 0;
            var c = Vector3.Lerp(s.A, s.B, t);
            float r = s.R0 + (s.R1 - s.R0) * t;
            float ox = x - c.X, oy = y - c.Y;
            float d2 = ox * ox + oy * oy;
            if (d2 >= r * r)
            {
                z = 0;
                normal = default;
                return false;
            }
            float dz = MathF.Sqrt(r * r - d2);
            z = c.Z + dz;
            normal = Vector3.Normalize(new Vector3(ox, oy, dz));
            return true;
        }
    }

    // ================================================================ head

    /// <summary>Radius of the skull at a height: a round crown, a wide jaw that narrows to a sharp chin.</summary>
    private static float SkullRadius(float dy)
    {
        if (dy <= -HeadUp || dy >= HeadDown)
            return 0;
        if (dy <= 0)
            return HeadR * MathF.Sqrt(1 - dy * dy / (HeadUp * HeadUp));
        float s = dy / HeadDown;
        return HeadR * MathF.Pow(1 - MathF.Pow(s, 1.7f), 0.9f);
    }

    /// <summary>Height of the head surface (with the ridge) at a point; 0 outside, so differences stay smooth.</summary>
    private static float HeadHeight(in MascotPose p, float x, float y)
    {
        float dx = x - (Cx + p.HeadDx + p.BodyDx);
        float dy = y - (HeadCy + p.HeadDy);
        float r = SkullRadius(dy);
        float q = r * r - dx * dx;
        if (q <= 0)
            return 0;
        float z = MathF.Sqrt(q);

        float u = (MathF.Asin(Math.Clamp(dx / r, -1f, 1f)) - p.HeadYaw) * HeadR;
        float a = MathF.Abs(u);
        if (a < RidgeHalf + RidgeRamp)
            z += RidgeHeight * Math.Clamp((RidgeHalf + RidgeRamp - a) / RidgeRamp, 0, 1);
        return z;
    }

    private static bool HeadSurface(in MascotPose p, float x, float y, out float z)
    {
        float dx = x - (Cx + p.HeadDx + p.BodyDx);
        float dy = y - (HeadCy + p.HeadDy);
        float r = SkullRadius(dy);
        z = 0;
        if (r <= 0 || dx * dx >= r * r)
            return false;
        z = HeadHeight(p, x, y) + 2f;   // the head sits in front of the neck
        return true;
    }

    private uint ShadeHead(in MascotPose p, float x, float y, int ix, int iy)
    {
        const float e = 0.45f;
        float zx = (HeadHeight(p, x + e, y) - HeadHeight(p, x - e, y)) / (2 * e);
        float zy = (HeadHeight(p, x, y + e) - HeadHeight(p, x, y - e)) / (2 * e);
        var n = Vector3.Normalize(new Vector3(-zx, -zy, 1));

        float dx = x - (Cx + p.HeadDx + p.BodyDx);
        float dy = y - (HeadCy + p.HeadDy);
        float r = SkullRadius(dy);
        float u = (MathF.Asin(Math.Clamp(dx / r, -1f, 1f)) - p.HeadYaw) * HeadR;
        float v = dy - p.LookDown;
        var uv = new Vector2(u, v);

        // Eyes: black teardrops, flush with the skull, with small lids along the top.
        foreach (float side in Sides)
        {
            var round = new Vector2(side * 3.75f, 1.9f);
            var tail = new Vector2(side * 8.1f, -1.7f);
            if (!InTeardrop(uv, round, tail, EyeRound, out float across))
                continue;

            float threshold = 1 - 2 * Math.Clamp(p.LidCover, 0, 1);
            if (across > threshold)
            {
                // Lid: skin a little darker, with a dark line along its edge.
                if (across < threshold + 0.32f && p.LidCover < 0.98f)
                    return SkinRamp[1];
                return ShadeSkin(n, ix, iy, p.Heat, -1);
            }
            if (Vector2.Distance(uv, round + new Vector2(side * -0.2f - 0.5f, -0.8f)) < 0.62f)
                return EyeGlint;
            return ShadeEye(n, ix, iy);
        }

        uint color = ShadeSkin(n, ix, iy, p.Heat);
        if (OnVein(uv, HeadVeins, 0.4f))
            color = Vein(color, p.Heat, 0.4f);
        return color;
    }

    /// <summary>
    /// Inside a teardrop running from a round end to a pointed tail? <paramref name="across"/> is the
    /// position across it, from -1 (lower edge) to 1 (upper edge), used for the lids.
    /// </summary>
    private static bool InTeardrop(Vector2 p, Vector2 round, Vector2 tail, float radius, out float across)
    {
        var axis = tail - round;
        float t = Math.Clamp(Vector2.Dot(p - round, axis) / axis.LengthSquared(), 0, 1);
        var centre = round + axis * t;
        float r = radius * MathF.Pow(1 - t, 0.85f);
        var offset = p - centre;
        across = 0;
        if (r <= 0.05f || offset.LengthSquared() >= r * r)
            return false;

        var up = Vector2.Normalize(new Vector2(axis.Y, -axis.X));
        if (up.Y > 0)
            up = -up;
        across = Vector2.Dot(offset, up) / r;
        return true;
    }

    // ================================================================ shading

    private static uint ShadeSkin(Vector3 n, int x, int y, float heat, int shift = 0)
    {
        float diffuse = MathF.Max(0, Vector3.Dot(n, Light));
        float rim = 0.24f * MathF.Pow(1 - MathF.Max(0, n.Z), 3);
        float spec = MathF.Pow(MathF.Max(0, Vector3.Dot(n, HalfVector)), 28);
        if (spec > 0.62f && shift == 0)
            return Shine;                                   // wet highlight

        float light = 0.16f + 0.84f * diffuse + rim + (spec > 0.36f ? 0.18f : 0);
        uint color = SkinRamp[Dither(light, SkinRamp.Length, x, y, shift)];
        return heat > 0.01f ? Lerp(color, FlushColor, 0.22f * heat) : color;
    }

    private static uint ShadeEye(Vector3 n, int x, int y)
    {
        float spec = MathF.Pow(MathF.Max(0, Vector3.Dot(n, HalfVector)), 60);
        if (spec > 0.5f)
            return Shine;
        float light = 0.15f + 0.85f * MathF.Max(0, Vector3.Dot(n, Light));
        return EyeRamp[Dither(light, EyeRamp.Length, x, y, 0)];
    }

    private static int Dither(float light, int levels, int x, int y, int shift)
    {
        float f = Math.Clamp(light, 0, 1) * (levels - 1) + shift;
        // Ordered dithering, kept to a narrow band around each tone boundary so surfaces read smooth,
        // with a dithered seam only where two tones meet.
        float threshold = 0.5f + ((Bayer[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f - 0.5f) * 0.45f;
        return Math.Clamp((int)MathF.Floor(f + threshold), 0, levels - 1);
    }

    /// <summary>Veins show through the skin: a partial blend, stronger and redder with heat.</summary>
    private static uint Vein(uint skin, float heat, float strength = 0.45f) =>
        Lerp(skin, heat > 0.01f ? Lerp(VeinBlue, VeinRed, heat) : VeinBlue, strength + 0.35f * heat);

    private bool OnChestVein(float x, float y, in MascotPose p)
    {
        var local = new Vector2(x - (Cx + p.BodyDx), y - _chestCy);
        return OnVein(local, ChestVeins, 0.38f);
    }

    private static bool OnVein(Vector2 p, Vector2[][] veins, float width)
    {
        foreach (float side in Sides)
        {
            var q =new Vector2(p.X * side * -1f, p.Y);   // mirror the right side onto the left
            foreach (var line in veins)
            {
                for (int k = 0; k + 1 < line.Length; k++)
                {
                    if (DistanceToSegment(q, line[k], line[k + 1]) < width)
                        return true;
                }
            }
        }
        return false;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    // ================================================================ passes

    /// <summary>Darkens pixels just behind a nearer part (arm over torso, chin over neck).</summary>
    private void ContactShadows(uint[] pixels)
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                if (!_filled[i])
                    continue;
                float z = _z[i];
                if (Nearer(x - 1, y, z) || Nearer(x + 1, y, z) || Nearer(x, y - 1, z))
                    pixels[i] = Lerp(pixels[i], 0xFF1E252D, 0.45f);
            }
        }
    }

    private bool Nearer(int x, int y, float z)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return false;
        int i = y * Width + x;
        return _filled[i] && _z[i] > z + 2.2f;
    }

    private void Outline(uint[] pixels)
    {
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                if (_filled[i])
                    continue;
                if (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1))
                    pixels[i] = OutlineColor;
            }
        }
    }

    private bool Filled(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && _filled[y * Width + x];

    private static void GroundShadow(in MascotPose p, uint[] pixels)
    {
        float cx = Cx + p.BodyDx * 0.5f;
        for (int y = Height - 3; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                float dx = (x + 0.5f - cx) / 10f, dy = (y + 0.5f - 64.6f) / 1.4f;
                int i = y * Width + x;
                if (dx * dx + dy * dy < 1 && pixels[i] == 0)
                    pixels[i] = ShadowColor;
            }
        }
    }

    // ================================================================ particles

    private static void Particles(in MascotPose p, uint[] pixels)
    {
        float t = p.Time;

        // Sweat: drops slide down the temples, following the skull as it turns, then fall away.
        for (int d = 0; d < p.SweatDrops; d++)
        {
            float side = d == 0 ? 1f : -1f;
            float phase = Frac(t / 1.7f + d * 0.45f);
            float v = -6f + phase * 13f;
            float r = SkullRadius(v);
            float theta = side * 7.4f / HeadR + p.HeadYaw;
            if (r <= 0 || MathF.Abs(theta) > 1.45f)
                continue;
            float x = Cx + p.HeadDx + p.BodyDx + r * MathF.Sin(theta);
            float y = HeadCy + p.HeadDy + v;
            float alpha = phase > 0.8f ? (1 - phase) / 0.2f : 1f;
            Blend(pixels, (int)x, (int)y, SweatLight, alpha);
            Blend(pixels, (int)x, (int)y + 1, SweatDark, alpha);
        }

        // Steam: wisps rising off the crown.
        if (p.Steam)
        {
            for (int k = 0; k < 4; k++)
            {
                float phase = Frac(t / 1.3f + k * 0.27f);
                float x = Cx + p.HeadDx + (k - 1.5f) * 2.6f + MathF.Sin(t * 3f + k) * 1.2f;
                float y = 4.5f - phase * 5.5f;
                float alpha = 0.9f * (1 - phase);
                Blend(pixels, (int)x, (int)y, 0xFFE8EEF2, alpha);
                Blend(pixels, (int)x, (int)y + 1, 0xFFE8EEF2, alpha * 0.5f);
            }
        }

        // Snoring: two z's drifting up and out to the right.
        if (p.Snore)
        {
            for (int k = 0; k < 2; k++)
            {
                float phase = Frac(t / 2.8f + k * 0.5f);
                int x = (int)(31f + phase * 7f);
                int y = (int)(10f - phase * 10f);
                float alpha = phase < 0.2f ? phase / 0.2f : 1 - (phase - 0.2f) / 0.8f;
                DrawGlyph(pixels, phase < 0.45f ? SmallZ : BigZ, x, y, alpha);
            }
        }
    }

    private static void DrawGlyph(uint[] pixels, string[] glyph, int left, int top, float alpha)
    {
        for (int gy = 0; gy < glyph.Length; gy++)
            for (int gx = 0; gx < glyph[gy].Length; gx++)
                if (glyph[gy][gx] == 'x')
                    Blend(pixels, left + gx, top + gy, SnoreColor, alpha);
    }

    private static void Blend(uint[] pixels, int x, int y, uint color, float alpha)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height || alpha <= 0.02f)
            return;
        int i = y * Width + x;
        uint under = pixels[i];
        float a = Math.Clamp(alpha * ((color >> 24) / 255f), 0, 1);
        if ((under >> 24) < 0xF0)
        {
            // Over transparency (or the soft ground shadow): just write the colour with its alpha.
            pixels[i] = (color & 0x00FFFFFF) | ((uint)(a * 255) << 24);
            return;
        }
        pixels[i] = Lerp(under, color | 0xFF000000, a);
    }

    // ================================================================ helpers

    private static float Frac(float v) => v - MathF.Floor(v);

    private static uint Lerp(uint a, uint b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        uint Channel(int shift) =>
            (uint)MathF.Round(((a >> shift) & 0xFF) + ((((b >> shift) & 0xFF) - (float)((a >> shift) & 0xFF)) * t));
        return (Channel(24) << 24) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
