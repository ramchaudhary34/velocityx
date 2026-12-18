using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Mathematical description of a car body, built from <see cref="VehicleData"/>.
    /// The body is a loft of rounded "super-ellipse" cross-sections along the car's length.
    /// t runs 0 (rear) to 1 (nose); theta goes round the section (0 = right side, 90° = top).
    /// Car space: +Z forward, +Y up, ground at y = 0.
    /// </summary>
    public class CarShape
    {
        public readonly VehicleData d;
        public readonly float L, W;
        public readonly float frontAxleZ, rearAxleZ, trackHalf, wheelR;

        public CarShape(VehicleData data)
        {
            d = data;
            L = d.length; W = d.width;
            wheelR = d.wheelRadius;
            float overhang = (L - d.wheelbase);
            frontAxleZ = L * 0.5f - overhang * d.frontOverhangShare;
            rearAxleZ = frontAxleZ - d.wheelbase;
            trackHalf = W * 0.5f - d.tireWidth * 0.5f - 0.035f;
        }

        public float Z(float t) => -L * 0.5f + t * L;
        public float T(float z) => (z + L * 0.5f) / L;
        public float FrontAxleT => T(frontAxleZ);
        public float RearAxleT => T(rearAxleZ);

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Height of the body's upper surface (the belt line under the cabin).</summary>
        public float Top(float t)
        {
            float cs = d.cabinFront, ce = d.cabinRear;
            if (t >= cs)
            {
                float u = (t - cs) / (1 - cs);
                return Mathf.Lerp(d.hoodHeight, d.noseHeight, Mathf.Pow(u, 1.8f));
            }
            if (t >= ce)
            {
                float u = (t - ce) / (cs - ce);
                return Mathf.Lerp(d.deckHeight, d.hoodHeight, Smooth(0, 1, u));
            }
            float r = (ce - t) / ce;
            return Mathf.Lerp(d.deckHeight, d.tailHeight, r * r);
        }

        public float Bottom(float t)
        {
            float y = d.groundClearance;
            y += 0.07f * Smooth(0.93f, 1f, t);      // splitter lifts toward the nose
            y += 0.16f * Smooth(0.09f, 0f, t);      // diffuser kicks up at the back
            float z = Z(t);
            float archR = wheelR + 0.05f;
            foreach (float az in new[] { frontAxleZ, rearAxleZ })
            {
                float dz = z - az;
                if (Mathf.Abs(dz) < archR)
                {
                    float arch = wheelR + Mathf.Sqrt(archR * archR - dz * dz) - 0.01f;
                    y = Mathf.Max(y, arch);
                }
            }
            return Mathf.Min(y, Top(t) - 0.11f);
        }

        public float HalfWidth(float t)
        {
            float tf = FrontAxleT, tr = RearAxleT;
            float f;
            if (t >= tf) f = Mathf.Lerp(1f, d.noseWidth, Smooth(tf, 1f, t));
            else if (t <= tr) f = Mathf.Lerp(d.tailWidth, 1f, Smooth(0f, tr, t));
            else
            {
                float mid = (t - tr) / (tf - tr);                 // 0 at rear axle, 1 at front axle
                float waist = Mathf.Sin(mid * Mathf.PI);          // 0 at axles, 1 in the middle
                f = Mathf.Lerp(1f, d.waist, Mathf.Pow(waist, 0.8f));
            }
            return W * 0.5f * f;
        }

        float FenderMask(float t)
        {
            float s = (wheelR * 1.6f) / L;
            float a = (t - FrontAxleT) / s, b = (t - RearAxleT) / s;
            return Mathf.Exp(-a * a) + Mathf.Exp(-b * b) * 1.15f;
        }

        static float Round(float dist, float radius, float p)
        {
            if (dist >= radius) return 1f;
            float u = 1f - Mathf.Max(dist, 0f) / radius;
            return Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(u, p)), 1f / p);
        }

        /// <summary>A point on the outer body skin.</summary>
        public Vector3 Body(float t, float theta)
        {
            float top = Top(t), bot = Bottom(t);
            float yc = (top + bot) * 0.5f, b = (top - bot) * 0.5f, a = HalfWidth(t);
            float dF = (1 - t) * L, dR = t * L;
            float fw = Round(dF, 0.42f, 2.6f) * Round(dR, 0.32f, 2.6f);
            float fh = Round(dF, 0.2f, 2f) * Round(dR, 0.14f, 2f);
            a *= Mathf.Lerp(0.02f, 1f, fw);
            b *= Mathf.Lerp(0.02f, 1f, fh);
            float c = Mathf.Cos(theta), s = Mathf.Sin(theta);
            float e = 2f / d.squareness;
            float x = a * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e);
            float yn = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e);
            float y = yc + b * yn;
            if (yn > 0) x *= 1f - d.tumblehome * yn * yn;
            else x *= 1f - 0.08f * yn * yn;
            if (s > 0)
            {
                float shoulder = Mathf.Pow(Mathf.Abs(Mathf.Sin(2 * theta)), 2f);
                y += d.fenderBulge * 0.6f * FenderMask(t) * shoulder * fh;
            }
            return new Vector3(x, y, Z(t));
        }

        public Vector3 BodyCenter(float t) => new Vector3(0, (Top(t) + Bottom(t)) * 0.5f, Z(t));

        // ---------------------------------------------------------------- cabin

        public float CabinT(float u) => Mathf.Lerp(d.cabinRear, d.cabinFront, u);

        public float Roof(float u)
        {
            float t = CabinT(u);
            float belt = Top(t) - 0.02f;
            float ws = d.windscreenShare, rs = d.rearWindowShare;
            float roof;
            if (u > 1 - ws)
            {
                float k = (u - (1 - ws)) / ws;                // 0 at top of screen, 1 at base
                roof = Mathf.Lerp(d.roofHeight, belt, Mathf.Pow(k, 1.35f));
            }
            else if (u < rs)
            {
                float k = u / rs;                             // 0 at deck, 1 at roof
                roof = Mathf.Lerp(belt, d.roofHeight, 1 - (1 - k) * (1 - k));
            }
            else
            {
                float k = (u - rs) / Mathf.Max(0.01f, 1 - ws - rs);
                roof = d.roofHeight + 0.025f * Mathf.Sin(k * Mathf.PI);
            }
            return Mathf.Max(roof, belt + 0.002f);
        }

        /// <summary>A point on the glasshouse. phi 0 = right sill, 90° = roof centre, 180° = left sill.</summary>
        public Vector3 Cabin(float u, float phi)
        {
            float t = CabinT(u);
            float belt = Top(t) - 0.02f;
            float roof = Roof(u);
            float hb = HalfWidth(t) * 0.84f;
            // Narrow the cabin toward both ends so it blends into hood and deck.
            float endTaper = Mathf.Lerp(0.78f, 1f, Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI));
            hb *= endTaper;
            float ht = hb * d.roofWidth;
            float c = Mathf.Cos(phi), s = Mathf.Sin(phi);
            const float e = 2f / 2.8f;
            float xn = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e);
            float yn = Mathf.Pow(Mathf.Abs(s), e);
            float y = belt + (roof - belt) * yn;
            float x = xn * Mathf.Lerp(hb, ht, yn);
            return new Vector3(x, y, Z(t));
        }

        public Vector3 CabinCenter(float u)
        {
            float t = CabinT(u);
            return new Vector3(0, Top(t) - 0.25f, Z(t));
        }

        public float DriverEyeHeight => Mathf.Min(d.roofHeight - 0.14f, Top(CabinT(0.5f)) + 0.32f);
        public float DriverZ => Z(CabinT(0.42f));
    }
}
