// System.Random for the MonoGame Homebrew Toolkit.
//
// The subtractive generator (Knuth) of .NET Framework. .NET 8 still uses exactly this
// algorithm for `new Random(seed)`, so a seeded Random gives the same numbers as under .NET
// and MonoGame. `new Random()` is seeded from the clock as .NET Framework did (.NET 8 uses
// xoshiro for unseeded instances; the numbers are random either way). The clock seed comes
// from the runtime (mgrt_bcl_random_seed): MGRT_SEED or, in the deterministic test mode
// (MGRT_FRAMES), a fixed seed, so test runs are reproducible.

using System.Runtime.InteropServices;

namespace System
{
    public class Random
    {
        private const int MBIG = int.MaxValue;
        private const int MSEED = 161803398;

        private int inext;
        private int inextp;
        private readonly int[] seedArray = new int[56];

        [DllImport("__Internal")]
        private static extern int mgrt_bcl_random_seed();

        public Random() : this(mgrt_bcl_random_seed()) { }

        public Random(int Seed)
        {
            int ii;
            int mj, mk;

            int subtraction = (Seed == int.MinValue) ? int.MaxValue : Math.Abs(Seed);
            mj = MSEED - subtraction;
            seedArray[55] = mj;
            mk = 1;
            for (int i = 1; i < 55; i++)
            {
                ii = (21 * i) % 55;
                seedArray[ii] = mk;
                mk = mj - mk;
                if (mk < 0) mk += MBIG;
                mj = seedArray[ii];
            }
            for (int k = 1; k < 5; k++)
            {
                for (int i = 1; i < 56; i++)
                {
                    seedArray[i] -= seedArray[1 + (i + 30) % 55];
                    if (seedArray[i] < 0) seedArray[i] += MBIG;
                }
            }
            inext = 0;
            inextp = 21;
        }

        protected virtual double Sample()
        {
            return InternalSample() * (1.0 / MBIG);
        }

        private int InternalSample()
        {
            int retVal;
            int locINext = inext;
            int locINextp = inextp;

            if (++locINext >= 56) locINext = 1;
            if (++locINextp >= 56) locINextp = 1;

            retVal = seedArray[locINext] - seedArray[locINextp];
            if (retVal == MBIG) retVal--;
            if (retVal < 0) retVal += MBIG;

            seedArray[locINext] = retVal;
            inext = locINext;
            inextp = locINextp;
            return retVal;
        }

        public virtual int Next()
        {
            return InternalSample();
        }

        private double GetSampleForLargeRange()
        {
            int result = InternalSample();
            bool negative = InternalSample() % 2 == 0;
            if (negative) result = -result;
            double d = result;
            d += (int.MaxValue - 1);
            d /= 2 * (uint)int.MaxValue - 1;
            return d;
        }

        public virtual int Next(int minValue, int maxValue)
        {
            if (minValue > maxValue)
                ThrowHelper.ArgumentOutOfRange();
            long range = (long)maxValue - minValue;
            if (range <= int.MaxValue)
                return (int)(Sample() * range) + minValue;
            return (int)((long)(GetSampleForLargeRange() * range) + minValue);
        }

        public virtual int Next(int maxValue)
        {
            if (maxValue < 0)
                ThrowHelper.ArgumentOutOfRange();
            return (int)(Sample() * maxValue);
        }

        public virtual double NextDouble()
        {
            return Sample();
        }

        public virtual void NextBytes(byte[] buffer)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] = (byte)(InternalSample() % (byte.MaxValue + 1));
        }
    }
}
