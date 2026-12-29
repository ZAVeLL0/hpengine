
#if IOS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Foundation;

namespace HPEngine
{
    static unsafe partial class Program
    {
        static string[] iosArgs;

        static int RunIos(string[] args)
        {
            string framework = Path.Combine(
                NSBundle.MainBundle.BundlePath,
                "Frameworks", "SDL3.framework", "SDL3");

            nint sdl = NativeLibrary.Load(framework);

            NativeLibrary.SetDllImportResolver(
                typeof(SDL.SDL3).Assembly,
                (name, _, _) => name == "SDL3" ? sdl : 0);

            iosArgs = args.Length > 0
                ? args
                : NSProcessInfo.ProcessInfo.Arguments
                    .Skip(1).ToArray();

            SDL.SDL3.SDL_SetHint(
                "SDL_ORIENTATIONS",
                "LandscapeLeft LandscapeRight");

            SDL.SDL3.SDL_SetHint(
                "SDL_TOUCH_MOUSE_EVENTS", "0");

            var runApp =
                (delegate* unmanaged[Cdecl]<
                    int, byte**,
                    delegate* unmanaged[Cdecl]<
                        int, byte**, int>,
                    void*, int>)
                NativeLibrary.GetExport(sdl, "SDL_RunApp");

            return runApp(0, null, &IosMain, null);
        }

        [UnmanagedCallersOnly(
            CallConvs = new[] { typeof(CallConvCdecl) })]
        static int IosMain(int argc, byte** argv)
        {
            try
            {
                string documents = Path.Combine(
                    NSHomeDirectory(),
                    "Documents");

                Directory.CreateDirectory(documents);

                string hp1 = Path.Combine(documents, "game");

                Directory.CreateDirectory(hp1);

                string readme = Path.Combine(
                    documents, "README.txt");

                if (!File.Exists(readme))
                {
                    File.WriteAllText(
                        readme,
                        "Copy installed Harry Potter PC game " +
                        "files into the game folder. " +
                        "System and Maps must be inside game.");
                }

                Console.WriteLine(
                    $"[iOS] Documents: {documents}");

                Console.WriteLine(
                    $"[iOS] Game folder: {hp1}");

                if (iosArgs.Contains("--root") ||
                    iosArgs.Contains("--selftest-gpu"))
                {
                    return Run(iosArgs);
                }

                if (Packaging.InstallRoot.Missing(hp1) is null)
                {
                    return Run(["--root", hp1, .. iosArgs]);
                }

                string message =
                    "Game folder created successfully.\n\n" +
                    "Open Files > On My iPhone > " +
                    "HPEngine or Harry Potter > game.\n\n" +
                    "Copy the installed PC game files there.\n" +
                    "System and Maps must be inside game.\n\n" +
                    "Restart HPEngine after copying.";

                Console.Error.WriteLine(message);
                FatalBox(message);

                return Packaging.InstallRoot.ExitCode;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);

                FatalBox(
                    "iOS storage or startup error:\n" +
                    error.Message);

                return 1;
            }
        }

        static string NSHomeDirectory()
        {
            return Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
        }
    }
}
#endif
