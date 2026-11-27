using System.Text;

namespace Dsp.Core.Blueprints;

/// <summary>
/// The checksum at the end of a blueprint string. It is MD5's structure with the game's own
/// starting values and round constants, so a standard MD5 gives a different answer.
/// </summary>
public static class Md5F
{
    private static readonly uint[] Start = [1732584193u, 4024216457u, 2562383102u, 271734598u];

    private static readonly uint[] T =
    [
        3614090360u, 3906451286u, 606105819u, 3250441966u, 4118548399u, 1200080426u, 2821735971u, 4249261313u,
        1770035416u, 2336552879u, 4294925233u, 2304563134u, 1805586722u, 4254626195u, 2792965006u, 968099873u,
        4129170786u, 3225465664u, 643717713u, 3384199082u, 3593408605u, 38024275u, 3634488961u, 3889429448u,
        569495014u, 3275163606u, 4107603335u, 1197085933u, 2850285829u, 4243563512u, 1735328473u, 2368359562u,
        4294588738u, 2272392833u, 1839030562u, 4259657740u, 2763975236u, 1272893353u, 4139469664u, 3200236656u,
        681279174u, 3936430074u, 3572445317u, 76029189u, 3654602809u, 3873151461u, 530742520u, 3299628645u,
        4096336452u, 1126891415u, 2878612391u, 4237533241u, 1700485571u, 2399980690u, 4293915773u, 2240044497u,
        1873313359u, 4264355552u, 2734768916u, 1309151649u, 4149444226u, 3174756917u, 718787259u, 3951481745u,
    ];

    private static readonly int[] Shift =
    [
        7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22, 7, 12, 17, 22,
        5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20, 5, 9, 14, 20,
        4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23, 4, 11, 16, 23,
        6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21, 6, 10, 15, 21,
    ];

    /// <summary>The checksum of a string's UTF-8 bytes, as 32 uppercase hex digits.</summary>
    public static string Compute(string message)
    {
        return Compute(Encoding.UTF8.GetBytes(message));
    }

    public static string Compute(byte[] message)
    {
        var padded = Pad(message);
        uint a0 = Start[0], b0 = Start[1], c0 = Start[2], d0 = Start[3];
        var x = new uint[16];
        for (var block = 0; block < padded.Length; block += 64)
        {
            for (var i = 0; i < 16; i++)
            {
                x[i] = BitConverter.ToUInt32(padded, block + (i * 4));
            }
            uint a = a0, b = b0, c = c0, d = d0;
            for (var step = 0; step < 64; step++)
            {
                uint f;
                int k;
                switch (step / 16)
                {
                    case 0:
                        f = (b & c) | (~b & d);
                        k = step;
                        break;
                    case 1:
                        f = (b & d) | (c & ~d);
                        k = ((5 * step) + 1) % 16;
                        break;
                    case 2:
                        f = b ^ c ^ d;
                        k = ((3 * step) + 5) % 16;
                        break;
                    default:
                        f = c ^ (b | ~d);
                        k = (7 * step) % 16;
                        break;
                }
                var sum = a + f + x[k] + T[step];
                var rotated = (sum << Shift[step]) | (sum >> (32 - Shift[step]));
                a = d;
                d = c;
                c = b;
                b += rotated;
            }
            a0 += a;
            b0 += b;
            c0 += c;
            d0 += d;
        }
        var digest = new byte[16];
        BitConverter.TryWriteBytes(digest.AsSpan(0), a0);
        BitConverter.TryWriteBytes(digest.AsSpan(4), b0);
        BitConverter.TryWriteBytes(digest.AsSpan(8), c0);
        BitConverter.TryWriteBytes(digest.AsSpan(12), d0);
        return Convert.ToHexString(digest);
    }

    private static byte[] Pad(byte[] message)
    {
        var length = message.Length;
        var padLength = (length % 64) < 56 ? 56 - (length % 64) : 120 - (length % 64);
        var padded = new byte[length + padLength + 8];
        message.CopyTo(padded, 0);
        padded[length] = 0x80;
        BitConverter.TryWriteBytes(padded.AsSpan(length + padLength), (long)length * 8);
        return padded;
    }
}
