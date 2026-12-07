using System;

namespace LightAudio
{
    // Maps a capture packet to output frames. Keep this independent of COM so
    // clock jitter and discontinuities can be exercised without a sound device.
    internal sealed class PacketTimeline
    {
        private readonly int rate;
        private readonly long startClock;
        private bool anchored;
        private ulong originDevice, previousDevice;
        private long originFrame;
        internal PacketTimeline(int sampleRate, long start) { rate = sampleRate; startClock = start; }
        internal long Position(ulong devicePosition, ulong qpc, uint flags, int frames, long writtenFrames, long now)
        {
            long clockFrame = writtenFrames; bool clockValid = false;
            if ((flags & 4) == 0 && qpc > 0 && qpc < Int64.MaxValue)
            {
                long candidate = ((long)qpc - startClock) * rate / 10000000;
                long current = (now - startClock) * rate / 10000000;
                if (candidate >= -rate && candidate <= current + rate / 10) { clockFrame = candidate; clockValid = true; }
            }
            // QPC timestamps contain sub-packet jitter. Rounding each timestamp to
            // samples inserts zeros or drops samples at otherwise continuous joins.
            // Use one clock anchor, then the device's exact integer sample positions.
            if ((flags & 4) != 0 || devicePosition > Int64.MaxValue) return writtenFrames;
            if (!anchored || devicePosition < previousDevice || devicePosition < originDevice)
            { originDevice = devicePosition; originFrame = clockValid ? clockFrame : writtenFrames; anchored = true; }
            long desired = originFrame + checked((long)(devicePosition - originDevice));
            // Resynchronize only for a real restart or a large silence/clock jump,
            // never for the few samples of jitter seen on ordinary audio packets.
            long tolerance = (flags & 1) != 0 ? rate / 20 : rate / 5;
            if (clockValid && Math.Abs(clockFrame - desired) > tolerance)
            { originDevice = devicePosition; originFrame = clockFrame; desired = clockFrame; }
            previousDevice = devicePosition; return desired;
        }
    }
}
