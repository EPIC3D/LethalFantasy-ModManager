using System;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;

namespace LFModManager.Core
{
    /// <summary>
    /// Ed25519 signature check (RFC 8032, 5.1.7). Check only: there is no secret here, so speed and timing do not matter
    /// and plain BigInteger math is enough. Windows' .NET Framework has no Ed25519 of its own.
    /// </summary>
    public static class Ed25519
    {
        static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
        static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");
        static readonly BigInteger D = Mod(-121665 * Inverse(121666));
        static readonly BigInteger SqrtM1 = BigInteger.ModPow(2, (P - 1) / 4, P);
        static readonly Point Base = Decode(EncodeY(Mod(4 * Inverse(5))));

        // extended coordinates: x = X/Z, y = Y/Z, T = X*Y/Z
        class Point { public BigInteger X, Y, Z, T; }

        static BigInteger Mod(BigInteger a) { a %= P; return a.Sign < 0 ? a + P : a; }
        static BigInteger Inverse(BigInteger a) => BigInteger.ModPow(Mod(a), P - 2, P);
        static BigInteger Number(byte[] littleEndian) => new BigInteger(littleEndian.Concat(new byte[] { 0 }).ToArray());
        static byte[] EncodeY(BigInteger y) { var b = y.ToByteArray(); Array.Resize(ref b, 32); return b; }

        /// <summary>Point from its 32 bytes, or null if the bytes are no valid (canonical) point.</summary>
        static Point Decode(byte[] bytes)
        {
            var b = (byte[])bytes.Clone();
            bool odd = (b[31] & 0x80) != 0;
            b[31] &= 0x7f;
            var y = Number(b);
            if (y >= P) return null;
            var u = Mod(y * y - 1);
            var v = Mod(D * y * y + 1);
            var x2 = Mod(u * Inverse(v));
            var x = BigInteger.ModPow(x2, (P + 3) / 8, P);
            if (Mod(x * x) != x2) x = Mod(x * SqrtM1);
            if (Mod(x * x) != x2) return null;
            if (x.IsZero && odd) return null;
            if (!x.IsEven != odd) x = P - x;
            return new Point { X = x, Y = y, Z = 1, T = Mod(x * y) };
        }

        static Point Add(Point p, Point q)
        {
            var a = Mod((p.Y - p.X) * (q.Y - q.X));
            var b = Mod((p.Y + p.X) * (q.Y + q.X));
            var c = Mod(2 * p.T * q.T * D);
            var d = Mod(2 * p.Z * q.Z);
            BigInteger e = b - a, f = d - c, g = d + c, h = b + a;
            return new Point { X = Mod(e * f), Y = Mod(g * h), Z = Mod(f * g), T = Mod(e * h) };
        }

        static Point Multiply(BigInteger n, Point p)
        {
            var r = new Point { X = 0, Y = 1, Z = 1, T = 0 };
            for (; n > 0; n >>= 1) { if (!n.IsEven) r = Add(r, p); p = Add(p, p); }
            return r;
        }

        public static bool Verify(byte[] publicKey, byte[] message, byte[] signature)
        {
            if (publicKey == null || message == null || signature == null || publicKey.Length != 32 || signature.Length != 64) return false;
            var rBytes = signature.Take(32).ToArray();
            var a = Decode(publicKey);
            var r = Decode(rBytes);
            var s = Number(signature.Skip(32).ToArray());
            if (a == null || r == null || s >= L) return false;
            byte[] hash;
            using (var sha = SHA512.Create())
            {
                sha.TransformBlock(rBytes, 0, 32, null, 0);
                sha.TransformBlock(publicKey, 0, 32, null, 0);
                sha.TransformFinalBlock(message, 0, message.Length);
                hash = sha.Hash;
            }
            // s*B == R + h*A
            var left = Multiply(s, Base);
            var right = Add(r, Multiply(Number(hash) % L, a));
            return Mod(left.X * right.Z) == Mod(right.X * left.Z) && Mod(left.Y * right.Z) == Mod(right.Y * left.Z);
        }
    }
}
