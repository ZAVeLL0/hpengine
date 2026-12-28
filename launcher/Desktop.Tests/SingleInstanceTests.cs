// SingleInstance.cs: two Launchers in one temp folder. The lock is the operating system's, per open file, so two objects in one
// process stand for two processes; the last case runs the holder on its own thread, as the window's timer does.
using HPEngine.Launcher;

static partial class T
{
    static void SingleInstanceCases()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "hp1-single-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
        try
        {
            var shortWait = TimeSpan.FromMilliseconds(300); var longWait = TimeSpan.FromSeconds(10);
            SingleInstance New(string user = "a b") => new(tmp, user);
            // A holder that polls as the window does; returns whether it was asked to close.
            Task<bool> Poll(SingleInstance h, bool busy, CancellationToken stop) => Task.Run(() =>
            {
                while (!stop.IsCancellationRequested) { if (h.Asked(busy)) return true; Thread.Sleep(20); }
                return false;
            });

            using (var a = New())
            {
                Check("single: the first Launcher starts and holds", a.Start(shortWait) && a.Holds);
                Check("single: nobody asked, nothing closes", !a.Asked(false) && a.Holds);
                using var other = New("someone"); Check("single: another user is not kept out", other.Start(shortWait) && other.Holds);
            }
            foreach (bool busy in new[] { false, true })
            {
                using var a = New(); using var b = New(); using var stop = new CancellationTokenSource();
                Check($"single: holds again (busy {busy})", a.Start(shortWait) && a.Holds);
                var poll = Poll(a, busy, stop.Token);
                bool opens = b.Start(longWait); stop.Cancel(); bool closed = poll.Result;
                if (busy) Check("single: a busy Launcher stays, the new one exits", !opens && !closed && a.Holds && !b.Holds);
                else Check("single: an idle Launcher closes, the new one takes over", opens && closed && !a.Holds && b.Holds);
                Check($"single: no request is left behind (busy {busy})", !(busy ? a : b).Asked(false));
            }
            using (var a = New()) using (var b = New())
            {
                a.Start(shortWait);
                Check("single: a hung Launcher does not keep the player out", b.Start(shortWait) && !b.Holds);
            }
            using (var a = New()) using (var b = New())
            {
                a.Start(shortWait); a.Dispose();
                Check("single: a restart releases the lock first", b.Start(TimeSpan.Zero) && b.Holds);
            }
        }
        finally { Directory.Delete(tmp, true); }
    }
}
