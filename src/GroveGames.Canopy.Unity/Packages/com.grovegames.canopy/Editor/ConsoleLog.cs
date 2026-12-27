using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace GroveGames.Canopy.Unity.Editor
{
    // The console as a short file for the agent, who pays for every line. The log of the Editor is mostly about the Editor,
    // and has an access token in it. A message that repeats is written ten times, and after the limit only errors go on.
    [InitializeOnLoad]
    internal static class ConsoleLog
    {
        private const string LinesKey = "GroveGames.Canopy.ConsoleLines";
        private const int MaxLines = 500;
        private const int MaxErrors = 100;
        private const int MaxRepeats = 10;
        private const int MaxStackLines = 6;

        private static readonly object s_lock = new object();
        private static readonly Dictionary<string, int> s_counts = new Dictionary<string, int>();
        private static StreamWriter? s_writer;
        private static int s_lines;

        static ConsoleLog()
        {
            if (!HiddenEditor.IsHidden)
            {
                return;
            }

            s_lines = SessionState.GetInt(LinesKey, 0);
            Open(FileMode.Append);
            Application.logMessageReceivedThreaded += OnMessage;
            CompilationPipeline.compilationStarted += _ => Restart();
            CompilationPipeline.assemblyCompilationFinished += OnCompiled;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Close;
        }

        private static void Open(FileMode mode)
        {
            try
            {
                var path = Path.Combine(ProjectKey.GetDirectory(ProjectKey.Get()), "console.log");
                s_writer = new StreamWriter(new FileStream(path, mode, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)) { AutoFlush = true };
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Canopy cannot write the console for the agent. {exception.Message}");
            }
        }

        private static void Restart()
        {
            lock (s_lock)
            {
                s_writer?.Dispose();
                s_writer = null;
                s_counts.Clear();
                s_lines = 0;
                Open(FileMode.Create);
            }
        }

        private static void Close()
        {
            lock (s_lock)
            {
                SessionState.SetInt(LinesKey, s_lines);
                s_writer?.Dispose();
                s_writer = null;
            }
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                Restart();
            }
        }

        private static void OnCompiled(string assembly, CompilerMessage[] messages)
        {
            foreach (var message in messages)
            {
                if (message.type == CompilerMessageType.Error)
                {
                    Write("error: " + message.message, string.Empty, true);
                }
            }
        }

        private static void OnMessage(string text, string stack, LogType type)
        {
            switch (type)
            {
                case LogType.Log:
                    Write("log: " + text, string.Empty, false);
                    break;
                case LogType.Warning:
                    Write("warning: " + text, string.Empty, false);
                    break;
                default:
                    Write("error: " + text, stack, true);
                    break;
            }
        }

        private static void Write(string text, string stack, bool isError)
        {
            lock (s_lock)
            {
                if (s_writer == null || s_lines >= MaxLines + MaxErrors || (s_lines >= MaxLines && !isError))
                {
                    return;
                }

                s_counts.TryGetValue(text, out var count);

                s_counts[text] = ++count;

                if (count > MaxRepeats + 1)
                {
                    return;
                }

                try
                {
                    s_writer.WriteLine(count > MaxRepeats ? "Repeats, so it is left out from here on: " + text : text);

                    // The same stack again tells nothing new.
                    if (count == 1)
                    {
                        WriteStack(stack);
                    }

                    if (++s_lines == MaxLines)
                    {
                        s_writer.WriteLine("From here on only errors.");
                    }
                }
                catch (IOException)
                {
                    // Logging it would come back here.
                    s_writer = null;
                }
            }
        }

        private static void WriteStack(string stack)
        {
            var lines = stack.Split(new[] { '\n' }, MaxStackLines + 1, StringSplitOptions.RemoveEmptyEntries);

            for (var i = 0; i < Math.Min(lines.Length, MaxStackLines); i++)
            {
                s_writer!.WriteLine("  " + lines[i]);
            }
        }
    }
}
