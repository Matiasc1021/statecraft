using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Deterrence.Harness
{
    /// <summary>
    /// ── DEVELOPMENT HARNESS (editor only) ───────────────────────────────
    /// Lets a script outside Unity drive the editor and read what happened,
    /// through plain files in the project's Logs folder:
    ///
    ///   Logs/de_compile.log   every compiler error and warning of the last build
    ///   Logs/de_console.log   every Debug.Log / warning / error / exception
    ///   Logs/de_status.txt    compiling? playing? when?  (rewritten every second)
    ///   Logs/de_cmd.txt       commands, one per line, executed and then deleted:
    ///       refresh                 re-import changed scripts and assets
    ///       recompile               force a script compilation
    ///       play | stop             enter / leave Play mode
    ///       shot NAME               save the Game view to Logs/NAME.png
    ///       call Type.Method [arg]  invoke a public static method (e.g. a test hook)
    ///
    /// It lives in its own editor-only assembly so it keeps working while the game
    /// code has compile errors — which is exactly when its log is needed.
    /// </summary>
    [InitializeOnLoad]
    public static class DeterrenceHarness
    {
        static readonly string Dir     = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
        static readonly string Compile = Path.Combine(Dir, "de_compile.log");
        static readonly string Console = Path.Combine(Dir, "de_console.log");
        static readonly string Status  = Path.Combine(Dir, "de_status.txt");
        static readonly string Cmd     = Path.Combine(Dir, "de_cmd.txt");
        static double _nextPoll;
        static readonly object _lock = new object();

        static DeterrenceHarness()
        {
            Directory.CreateDirectory(Dir);
            CompilationPipeline.compilationStarted += _ => Safe(() => File.WriteAllText(Compile, Stamp() + " compilation started\n"));
            CompilationPipeline.assemblyCompilationFinished += OnAssembly;
            CompilationPipeline.compilationFinished += _ => Safe(() => File.AppendAllText(Compile, Stamp() + " compilation finished\n"));
            Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += s => Append(Console, Stamp() + " [playmode] " + s + "\n");
            Append(Console, Stamp() + " [harness] domain loaded\n");
        }

        static string Stamp() => DateTime.Now.ToString("HH:mm:ss");

        static void Safe(Action a) { try { a(); } catch { } }

        static void Append(string path, string text) { lock (_lock) Safe(() => File.AppendAllText(path, text)); }

        static void OnAssembly(string assembly, CompilerMessage[] messages)
        {
            var sb = new StringBuilder();
            sb.Append(Stamp()).Append(" assembly ").Append(Path.GetFileName(assembly)).Append('\n');
            foreach (var m in messages)
            {
                if (m.type == CompilerMessageType.Warning && m.message.Contains("CS0414")) continue;
                sb.Append(m.type == CompilerMessageType.Error ? "ERROR " : "warn  ").Append(m.message).Append('\n');
            }
            Append(Compile, sb.ToString());
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log && !message.StartsWith("[Deterrence]") && !message.StartsWith("[Harness]")) return;
            var sb = new StringBuilder();
            sb.Append(Stamp()).Append(' ').Append(type).Append(": ").Append(message).Append('\n');
            if (type == LogType.Exception || type == LogType.Error)
            {
                var lines = (stack ?? "").Split('\n');
                for (int i = 0; i < lines.Length && i < 8; i++) if (lines[i].Trim().Length > 0) sb.Append("    ").Append(lines[i].Trim()).Append('\n');
            }
            Append(Console, sb.ToString());
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 0.5;
            Safe(() => File.WriteAllText(Status,
                $"time {DateTime.Now:HH:mm:ss}\ncompiling {EditorApplication.isCompiling}\nupdating {EditorApplication.isUpdating}\nplaying {EditorApplication.isPlaying}\npaused {EditorApplication.isPaused}\n"));
            if (!File.Exists(Cmd)) return;
            string[] lines;
            try { lines = File.ReadAllLines(Cmd); File.Delete(Cmd); } catch { return; }
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                Append(Console, Stamp() + " [harness] > " + line + "\n");
                try { Run(line); }
                catch (Exception e) { Append(Console, Stamp() + " [harness] failed: " + e.Message + "\n"); }
            }
        }

        static void Run(string line)
        {
            var parts = line.Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "refresh": AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate); break;
                case "recompile": CompilationPipeline.RequestScriptCompilation(); break;
                case "play":    EditorApplication.isPlaying = true; break;
                case "stop":    EditorApplication.isPlaying = false; break;
                case "pause":   EditorApplication.isPaused = !EditorApplication.isPaused; break;
                case "shot":
                    var name = parts.Length > 1 ? parts[1] : "shot";
                    ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name + ".png"));
                    break;
                case "call":
                    Call(parts[1], parts.Length > 2 ? parts[2] : null);
                    break;
                default:
                    Append(Console, Stamp() + " [harness] unknown command\n");
                    break;
            }
        }

        /// <summary>Invoke a public static method by "Namespace.Type.Method" with an optional string argument.</summary>
        static void Call(string target, string arg)
        {
            int dot = target.LastIndexOf('.');
            string typeName = target.Substring(0, dot), method = target.Substring(dot + 1);
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t == null) continue;
                var mi = t.GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (mi == null) continue;
                var ps = mi.GetParameters();
                var result = mi.Invoke(null, ps.Length == 0 ? null : new object[] { arg });
                Append(Console, Stamp() + " [harness] " + target + " -> " + (result ?? "ok") + "\n");
                return;
            }
            Append(Console, Stamp() + " [harness] not found: " + target + "\n");
        }
    }
}
