using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WAD.EditorTools
{
    /// <summary>
    /// Batch-Validierung: laedt jede Szene und prueft
    ///  1) alle Debug-Error/Exception/Warning-Logs beim Laden,
    ///  2) "Missing Script" - MonoBehaviours,
    ///  3) BROKEN IN-SCENE REFERENCES: jede {fileID, guid:<SceneGuid>} -Referenz
    ///     (also jede Objektreferenz INSIDE der Szene) muss auf ein existierendes
    ///     Objekt der geladenen Szene zeigen. Damit werden null-/verwaiste
    ///     serialized Referenzen gefunden, die zur Laufzeit NullReferenceException
    ///     werfen wuerden - ohne Awake-False-Positives.
    /// Aufruf: Unity -batchmode -nographics -executeMethod WAD.EditorTools.SceneValidator.ValidateAll
    /// </summary>
    public static class SceneValidator
    {
        private static readonly List<string> logErrors = new List<string>();
        private static readonly List<string> logWarnings = new List<string>();
        private static int captured = 0;

        private static bool HandlerEnabled() => captured < 500;

        [InitializeOnLoadMethod]
        private static void HookLogs()
        {
            Application.logMessageReceived += OnLog;
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (!HandlerEnabled()) return;
            if (type == LogType.Log) return;
            string line = condition.Replace('\n', ' ');
            if (line.Length > 300) line = line.Substring(0, 300) + " ...";
            if (line.Contains("Licensing") || line.Contains("curl") || line.Contains("Curl")) return;
            if (type == LogType.Exception || type == LogType.Error) logErrors.Add($"[{type}] {line}");
            else if (type == LogType.Warning) logWarnings.Add($"[Warn] {line}");
            captured++;
        }

        private static string Report(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== SCENE VALIDATION: {path} ===");
            sb.AppendLine($"Errors ({logErrors.Count}):");
            foreach (var e in logErrors) sb.AppendLine("  " + e);
            sb.AppendLine($"Warnings ({logWarnings.Count}):");
            foreach (var w in logWarnings) sb.AppendLine("  " + w);
            return sb.ToString();
        }

        [MenuItem("WAD/Validate All Scenes (Batch)")]
        public static void ValidateAll()
        {
            var scenePaths = new List<string>();
            for (int i = 0; i < EditorBuildSettings.scenes.Length; i++)
            {
                var s = EditorBuildSettings.scenes[i];
                if (s.enabled) scenePaths.Add(s.path);
            }
            foreach (var extra in new[]
            {
                "Assets/Scenes/SampleScene.unity",
                "Assets/Scenes/ShootingRange.unity",
                "Assets/Scenes/TestScene.unity",
                "Assets/Scenes/MainMenu.unity"
            })
            {
                if (File.Exists(extra) && !scenePaths.Contains(extra)) scenePaths.Add(extra);
            }

            var total = new StringBuilder();
            int totalMissing = 0, totalBroken = 0;

            foreach (var path in scenePaths)
            {
                logErrors.Clear();
                logWarnings.Clear();
                captured = 0;

                if (!File.Exists(path))
                {
                    total.AppendLine($"=== {path}: DATEI NICHT GEFUNDEN ===");
                    continue;
                }

                var loaded = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (!loaded.IsValid())
                {
                    total.AppendLine($"=== {path}: SENE LADEN FEHLGESCHLAGEN ===");
                    total.AppendLine(Report(path));
                    continue;
                }

                int missing = CountMissingScripts(total, path);
                (int broken, string brokenReport) = FindBrokenSceneRefs(path);
                totalMissing += missing;
                totalBroken += broken;
                total.AppendLine(brokenReport);
                total.AppendLine(Report(path));
            }

            total.Insert(0, $"TOTAL MISSING SCRIPTS: {totalMissing} | TOTAL BROKEN IN-SCENE REFS: {totalBroken}\n\n");
            Debug.Log(total.ToString(), null);
        }

        private static int CountMissingScripts(StringBuilder sb, string scenePath)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath);
            var roots = scene.GetRootGameObjects();
            var queue = new Queue<GameObject>();
            foreach (var r in roots) queue.Enqueue(r);
            int missing = 0, checkedGOs = 0;
            while (queue.Count > 0)
            {
                var go = queue.Dequeue();
                checkedGOs++;
                for (int i = 0; i < go.transform.childCount; i++)
                    queue.Enqueue(go.transform.GetChild(i).gameObject);
                foreach (var mb in go.GetComponents<MonoBehaviour>())
                {
                    // Missing Script: der Typ ist exakt MonoBehaviour (kein abgeleitetes).
                    if (mb != null && mb.GetType() == typeof(MonoBehaviour))
                    {
                        missing++;
                        sb.AppendLine($"  MISSING SCRIPT on '{PathOf(go)}'");
                    }
                }
            }
            sb.AppendLine($"  [missing-scripts] objects checked: {checkedGOs}, missing: {missing}");
            return missing;
        }

        /// <summary> Geht die YAML-Datei der Szene durch und prueft jede Referenz,
        /// deren guid auf die Szene selbst zeigt (in-scene Objektreferenz). Zeigt
        /// sie auf ein fileID, das nicht existiert => broken reference.
        /// </summary>
        private static (int broken, string report) FindBrokenSceneRefs(string scenePath)
        {
            var sb = new StringBuilder();
            string full = Path.GetFullPath(scenePath);
            string content = File.ReadAllText(full);

            // 1) Eigener GUID der Szene (aus der .meta-Datei)
            string sceneGuid = ReadGuidFromMeta(full + ".meta");
            if (sceneGuid == null)
            {
                sb.AppendLine($"  [broken-refs] KEIN GUID fuer {scenePath} gefunden - uebersprungen");
                return (0, sb.ToString());
            }

            // 2) Alle existierenden Objekt-IDs (fileIDs) der geladenen Szene sammeln.
            //    Wir nehmen die scene-GUID als Referenz und ermitteln gueltige IDs aus
            //    den Objekt-Headern der YAML ("--- !u!<classid> &<fileID>").
            var validIds = new HashSet<long>();
            var headerRe = new System.Text.RegularExpressions.Regex(@"^--- !u!\d+ &(\d+)", System.Text.RegularExpressions.RegexOptions.Multiline);
            foreach (System.Text.RegularExpressions.Match m in headerRe.Matches(content))
                validIds.Add(long.Parse(m.Groups[1].Value));

            // 3) Jede in-scene Referenz pruefen: "{fileID: X, guid: <sceneGuid>...".
            //    Referenzen auf die Szene selbst koennen NUR auf Szene-Objekte zeigen.
            var refRe = new System.Text.RegularExpressions.Regex(
                @"fileID:\s*(\d+),\s*guid:\s*" + System.Text.RegularExpressions.Regex.Escape(sceneGuid));
            int broken = 0;
            var reported = new HashSet<string>();
            foreach (System.Text.RegularExpressions.Match m in refRe.Matches(content))
            {
                long id = long.Parse(m.Groups[1].Value);
                if (id == 0) continue; // null-Referenz, ok
                if (validIds.Contains(id)) continue;
                broken++;
                // Kontext: 200 Zeichen vorher, damit die Feld-/Objekt-Zeile sichtbar ist
                int ctxStart = System.Math.Max(0, m.Index - 220);
                string ctx = content.Substring(ctxStart, System.Math.Min(240, m.Index - ctxStart))
                                  .Replace('\n', '|').Trim();
                string key = id + ":" + ctx.Length;
                if (reported.Add(key) && reported.Count <= 50)
                    sb.AppendLine($"  BROKEN REF fileID={id} ctx: ...{ctx}");
            }
            sb.AppendLine($"  [broken-refs] in-scene refs checked, broken: {broken}, valid object headers: {validIds.Count}");
            return (broken, sb.ToString());
        }

        private static string ReadGuidFromMeta(string metaPath)
        {
            if (!File.Exists(metaPath)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(metaPath), @"guid:\s*([a-f0-9]{32})");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string PathOf(GameObject go)
        {
            var sb = new StringBuilder(go.name);
            var t = go.transform.parent;
            while (t != null)
            {
                sb.Insert(0, t.name + "/");
                t = t.parent;
            }
            return sb.ToString();
        }
    }
}
