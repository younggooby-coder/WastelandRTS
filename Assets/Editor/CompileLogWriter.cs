using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Wasteland.EditorTools
{
    /// <summary>
    /// After every script compile, writes the result to Logs/CompileErrors.txt in the project folder,
    /// so compile errors can be checked without looking at the Unity window. (Logs is ignored by git.)
    /// </summary>
    [InitializeOnLoad]
    public static class CompileLogWriter
    {
        static readonly List<CompilerMessage> errors = new List<CompilerMessage>();
        static int warningCount;

        static string LogPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "CompileErrors.txt");

        static CompileLogWriter()
        {
            CompilationPipeline.compilationStarted -= OnStarted;
            CompilationPipeline.compilationStarted += OnStarted;
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyFinished;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyFinished;
            CompilationPipeline.compilationFinished -= OnFinished;
            CompilationPipeline.compilationFinished += OnFinished;

            // Unity only reloads scripts after a successful compile, so reaching this point means everything compiled.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                Write("Scripts loaded at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\nRESULT: OK - no compile errors\n");
        }

        static void OnStarted(object context)
        {
            errors.Clear();
            warningCount = 0;
        }

        static void OnAssemblyFinished(string assemblyPath, CompilerMessage[] messages)
        {
            foreach (var m in messages)
            {
                if (m.type == CompilerMessageType.Error) errors.Add(m);
                else if (m.type == CompilerMessageType.Warning) warningCount++;
            }
        }

        static void OnFinished(object context)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Compiled at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (errors.Count == 0)
            {
                sb.AppendLine("RESULT: OK - no compile errors (" + warningCount + " warnings)");
            }
            else
            {
                sb.AppendLine("RESULT: " + errors.Count + " compile error(s)");
                foreach (var e in errors)
                    sb.AppendLine(e.file + "(" + e.line + "," + e.column + "): " + e.message);
            }
            Write(sb.ToString());
        }

        static void Write(string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.WriteAllText(LogPath, text);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RTS] Couldn't write compile log: " + ex.Message);
            }
        }
    }
}
