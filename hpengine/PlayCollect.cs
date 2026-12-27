using System;
using System.Diagnostics;
using System.Globalization;
using HP1.UEScript;

namespace HPEngine
{
    /// <summary>
    /// THE ENGINE TAKES ITS OWN COLLECTIONS IN PLAY (HP1 / HP2; DECISIONS 2026-12-26; NOT ORIGINAL, scheduling only). Left to the
    /// runtime, a collection comes when its budget is used up, at any moment: a rare one copies all that 100-400 MB of allocation
    /// left alive while every thread stands still (10-22 ms on an M1 Pro), inside a frame or a tick. Here a small one is taken
    /// every EveryBytes of allocation, by the window thread, right after a frame went to the display, while no Core tick runs and
    /// the next frame is further away than such a collection takes.
    /// Generation 1, not 0: what survived the last one leaves for generation 2, so the old objects that point at it are not looked
    /// through again at every following collection.
    /// Between two of them the runtime is told not to collect (a no-GC region with room for three times EveryBytes): it sets its
    /// budget by what the last collection left alive, next to nothing here, and within minutes collected 3 times a second by itself.
    /// More than the room, or no room: the runtime collects as always.
    /// OFF SINCE 1.5.4 (DECISIONS 2026-12-27): generation 1 only, every EveryBytes, puts off the full collections the runtime would
    /// take. Where a level allocates much (Adv11aCorridor, ~200 MB/s) the old heap grew to 11.5 GB on a Deck.
    /// </summary>
    static class PlayCollect
    {
        // HPENGINE_TEST_COLLECT=<MB> (a test hook): on, with this amount. Unset or 0: the runtime collects when it wants
        public const long DefaultEveryMb = 0;
        static readonly long EveryBytes = (long.TryParse(Environment.GetEnvironmentVariable("HPENGINE_TEST_COLLECT"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long mb) ? mb : DefaultEveryMb) << 20;

        // The first collections after a load come at a quarter of the amount: what the level fills for the first time in play (caches,
        // buffers that grow, 10-13 MB on HP2) is then copied in several pauses, not in one of 5-8 ms.
        public const int EarlyCollections = 8, EarlyShare = 4;
        static int s_sinceLoad;

        const int Window = 8;                  // the collections the expected length is the longest of
        const double FirstMs = 2, SpareMs = 0.5;
        static readonly double[] s_last = new double[Window];
        static int s_n;
        static long s_from;                    // the process's allocated bytes at our last collection or load: the runtime's own do not count, a small budget of it would put ours off for ever
        static int s_count, s_full;            // GC.CollectionCount(0) and (2) at the last look
        static long s_fullIndex;               // not 0: a full collection of this index or later may still run in the background

        // Since the last [Pace] line: ours, and the longest time the window thread spent in one.
        public static int Taken; public static double TakenMaxMs;

        // toNextFrameMs: how long the window thread has until its next frame is due.
        public static void AfterFrame(bool coreIdle, bool load, double toNextFrameMs)
        {
            if (EveryBytes <= 0) return;
            long now = GC.GetTotalAllocatedBytes(false); int count = GC.CollectionCount(0);
            NoteFull(s_count);
            if (load) { if (coreIdle) UELevelRuntime.EndNoCollections(); s_from = now; s_count = count; s_sinceLoad = 0; return; }   // a load settles the heap itself (LoadSettle)
            s_count = count;
            // A full one that ran in the background is over: ours now, so that the time without a region is short.
            long every = s_sinceLoad < EarlyCollections ? EveryBytes / EarlyShare : EveryBytes;
            bool over = s_fullIndex != 0 && FullIsOver();
            if (over) s_fullIndex = 0;
            if (!Due(over ? Math.Max(now - s_from, every) : now - s_from, every, coreIdle, toNextFrameMs, Expected())) return;
            long t0 = Stopwatch.GetTimestamp();
            if (coreIdle) UELevelRuntime.EndNoCollections();
            // blocking: false - an ephemeral collection stops the threads either way; if the runtime makes a full one of it, it runs in
            // the background and the caller does not wait for its end (blocking: true did: 65 ms of the window thread).
            GC.Collect(1, GCCollectionMode.Forced, blocking: false, compacting: false);
            NoteFull(count);
            // The region waits for a full collection that runs in the background (115-233 ms measured): not opened during one. Nor
            // while a tick runs: a save on Core's thread sets the collector's mode, which an open region forbids.
            if (coreIdle && s_fullIndex == 0) UELevelRuntime.NoCollections(3 * EveryBytes);
            double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            s_last[s_n++ % Window] = ms;
            Taken++; s_sinceLoad++; TakenMaxMs = Math.Max(TakenMaxMs, ms);
            s_from = GC.GetTotalAllocatedBytes(false); s_count = GC.CollectionCount(0); s_full = GC.CollectionCount(2);
        }

        // A full collection since the last look (its index is above the count then): remembered until it is over.
        static void NoteFull(int countBefore)
        {
            int full = GC.CollectionCount(2);
            if (full == s_full) return;
            s_full = full; s_fullIndex = countBefore + 1L;
        }

        static bool FullIsOver() => GC.GetGCMemoryInfo(GCKind.Background).Index >= s_fullIndex || GC.GetGCMemoryInfo(GCKind.FullBlocking).Index >= s_fullIndex;

        static double Expected()
        {
            double m = s_n < Window ? FirstMs : 0;
            foreach (double v in s_last) m = Math.Max(m, v);
            return m + SpareMs;
        }

        /// <summary>From `every` on: at a moment that hides it (Core idle, the next frame further away than it takes). From one
        /// and a half: Core idle is enough. From twice: now, before the room is used up.</summary>
        public static bool Due(long allocated, long every, bool coreIdle, double toNextFrameMs, double expectedMs)
            => allocated >= every && (allocated >= 2 * every || coreIdle && (allocated >= every + every / 2 || toNextFrameMs >= expectedMs));
    }
}
