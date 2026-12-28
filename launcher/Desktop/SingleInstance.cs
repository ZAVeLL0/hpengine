// One Launcher at a time (author 2026-12-27). On the Deck a Launcher left open since an earlier start kept reading the gamepad
// (Game Mode: the pad acts without window focus) while the game ran from a second one, updated itself and came in front of it.
// The first Launcher holds a lock file. A later one leaves a request next to it: an idle holder closes and the new one takes
// over; a busy holder (a game, an install, an update, a data move) answers "busy" and the new one exits. A holder that does not
// answer (hung) does not keep the player out: after Wait the new one opens without the lock. macOS: LaunchServices already
// keeps one instance, and Launcher.swift reads the pad only while it is active.
namespace HPEngine.Launcher;

public sealed class SingleInstance : IDisposable
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);
    public static SingleInstance Current;   // set by Program.Main

    readonly string _lock, _ask, _busy;
    FileStream _held;

    // One name per user in the temp folder (portable mode: its own, Program.PortableTemp).
    public SingleInstance(string dir, string user)
    {
        string name = Path.Combine(dir, "hpengine-launcher-" + string.Concat(user.Select(c => char.IsLetterOrDigit(c) ? c : '_')));
        _lock = name + ".lock"; _ask = name + ".ask"; _busy = name + ".busy";
    }

    public bool Holds => _held != null;

    bool TryHold()
    {
        try { _held = new FileStream(_lock, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        Remove(_ask); Remove(_busy);
        return true;
    }

    // False: a busy Launcher is running, this one must exit.
    public bool Start(TimeSpan wait)
    {
        if (TryHold()) return true;
        Remove(_busy);
        try { File.WriteAllText(_ask, ""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
        for (var t = System.Diagnostics.Stopwatch.StartNew(); t.Elapsed < wait; Thread.Sleep(50))
        {
            if (TryHold()) return true;
            if (File.Exists(_busy)) { Remove(_busy); return false; }
        }
        return true;
    }

    // The holder's side, polled on its UI thread. True: idle and asked to go, the lock is released and the caller closes.
    public bool Asked(bool busy)
    {
        if (_held == null || !File.Exists(_ask)) return false;
        if (!busy) { Dispose(); return true; }   // the new one removes the request once it holds the lock
        Remove(_ask);
        try { File.WriteAllText(_busy, ""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return false;
    }

    static void Remove(string f) { try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    // Before this Launcher starts its own successor (a changed data folder).
    public void Dispose() { _held?.Dispose(); _held = null; }
}
