using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using NUnit.Framework;
using Game.Characters.Combat;
using Game.Characters.Core;

namespace Game.Tests.EditMode
{
    public sealed class ArchitectureRedlineTests
    {
        private const string CharacterPath = "Characters/Core/Character.cs";

        private const string ManagerPath = "Game/CharacterSimulationManager.cs";

        private const string MotorPath = "Characters/Movement/CharacterMotorComponent.cs";

        private const string UpdateDeclaration = @"\bvoid\s+Update\s*\(\s*\)";

        private const string MoveWorldDeclaration = @"\bprivate\s+void\s+MoveWorld\s*\(\s*(?:UnityEngine\s*\.\s*)?Vector3\s+\w+\s*\)";

        private const string ControllerType = @"\b(?:UnityEngine\s*\.\s*)?CharacterController\b";

        private const string GetController = @"\bGetComponent(?:InChildren|InParent)?\s*<\s*" + ControllerType + @"\s*>\s*\([^()]*\)";

        private static readonly Regex CommentsAndLiterals = new Regex(
            @"//[^\r\n]*|/\*[\s\S]*?\*/|@""(?:""""|[^""])*""|""(?:\\.|[^""\\\r\n])*""|'(?:\\.|[^'\\\r\n])*'");

        private static readonly Regex TextRedlines = new Regex(@"TODO|FIXME|NotImplementedException|\t|//\s*\.\.\.|//\s*其余同上");

        private static readonly Regex CodeRedlines = new Regex(
            UpdateDeclaration + @"|\bTime\s*\.\s*(?:deltaTime|unscaledDeltaTime)\b|\bSetTrigger\s*\(|\bapplyRootMotion\s*=\s*true\b");

        public static IEnumerable<string> ScriptPaths()
        {
            string root = Path.Combine(Application.dataPath, "Scripts");
            foreach (string path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                yield return path.Substring(root.Length + 1).Replace('\\', '/');
            }
        }

        [TestCaseSource(nameof(ScriptPaths))]
        public void ScriptRespectsArchitectureRedlines(string relativePath)
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath, "Scripts", relativePath));
            string code = CommentsAndLiterals.Replace(source, match => new string(' ', match.Length));
            var violations = new List<string>();

            foreach (Match match in TextRedlines.Matches(source))
            {
                Report(violations, relativePath, source, match.Index, match.Value == "\t" ? "Tab" : match.Value);
            }

            foreach (Match match in CodeRedlines.Matches(code))
            {
                if ((relativePath == CharacterPath || relativePath == ManagerPath)
                    && (Regex.IsMatch(match.Value, UpdateDeclaration)
                        || (Regex.IsMatch(match.Value, @"^Time\s*\.\s*deltaTime$") && IsInsideMethod(code, match.Index, UpdateDeclaration))))
                {
                    continue;
                }

                Report(violations, relativePath, source, match.Index, match.Value);
            }

            if (relativePath == CharacterPath || relativePath == ManagerPath)
            {
                Assert.That(Regex.Matches(code, UpdateDeclaration).Count, Is.EqualTo(1));
                Assert.That(Regex.Matches(code, @"\bTime\s*\.\s*deltaTime\b").Count, Is.EqualTo(1));
            }

            CheckControllerMoves(relativePath, source, code, violations);
            if (relativePath != MotorPath)
            {
                const string directRootWrite = @"\b(?:Owner|character|_character)\s*\.\s*transform\s*\.\s*"
                    + @"(?:position\s*=(?!=)|SetPositionAndRotation\s*\(|Translate\s*\()";
                foreach (Match match in Regex.Matches(code, directRootWrite))
                {
                    Report(violations, relativePath, source, match.Index, "Character root position");
                }
            }

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SceneDriverHasExclusiveClockAndRestoresPreviousOwner(bool previousDrive)
        {
            var fixture = new Stage3CombatEditModeTests();
            GameObject root = new GameObject("场景驱动");
            CombatConfig config = ScriptableObject.CreateInstance<CombatConfig>();
            try
            {
                Character character = fixture.Hero();
                character.UseInternalUpdate = previousDrive;
                var manager = root.AddComponent<CharacterSimulationManager>();
                manager.ManualDrive = true;
                manager.Configure(config);
                Assert.That(manager.Register(character), Is.True);
                Assert.That(character.UseInternalUpdate, Is.False);
                character.UseInternalUpdate = true;
                Assert.That(character.UseInternalUpdate, Is.False);
                int before = character.Motor.SubmissionCount;
                manager.SimulateFrame(1f / 60f);
                Assert.That(character.Motor.SubmissionCount - before, Is.EqualTo(1));
                Assert.That(manager.SyncCount, Is.EqualTo(1));
                manager.Unregister(character);
                Assert.That(character.UseInternalUpdate, Is.EqualTo(previousDrive));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(config);
                fixture.TearDown();
            }
        }

        private static void CheckControllerMoves(string path, string source, string code, List<string> violations)
        {
            var receivers = new HashSet<string>(StringComparer.Ordinal)
            {
                "CharacterController"
            };
            string declaration = ControllerType + @"\s*\??\s+(@?\w+)|\bvar\s+(@?\w+)\s*=\s*(?:[\w.]+\s*\.\s*)?" + GetController;
            foreach (Match match in Regex.Matches(code, declaration))
            {
                string name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                receivers.Add(Regex.Escape(name));
            }

            string cast = @"\(\s*\(\s*" + ControllerType + @"\s*\)[^();]+\)|\bas\s+" + ControllerType + @"\s*\)";
            string receiver = @"(?:" + GetController + "|" + cast + @"|(?<!\w)(?:" + string.Join("|", receivers) + @"))";
            foreach (Match match in Regex.Matches(code, receiver + @"\s*\??\.\s*Move\s*\("))
            {
                if (path != MotorPath || !IsInsideMethod(code, match.Index, MoveWorldDeclaration))
                {
                    Report(violations, path, source, match.Index, "CharacterController.Move");
                }
            }
        }

        private static bool IsInsideMethod(string code, int position, string declaration)
        {
            Match method = Regex.Match(code, declaration + @"\s*(\{|=>)");
            if (!method.Success || position < method.Index + method.Length)
            {
                return false;
            }

            int start = method.Index + method.Length;
            if (method.Groups[1].Value == "=>")
            {
                int end = code.IndexOf(';', start);
                return end >= position;
            }

            int depth = 1;
            for (int index = start; index < position && depth > 0; index++)
            {
                if (code[index] == '{')
                {
                    depth++;
                }
                else if (code[index] == '}')
                {
                    depth--;
                }
            }

            return depth > 0;
        }

        private static void Report(List<string> violations, string path, string source, int position, string rule)
        {
            int line = 1;
            for (int index = 0; index < position; index++)
            {
                if (source[index] == '\n')
                {
                    line++;
                }
            }

            violations.Add($"Assets/Scripts/{path}:{line} {rule}");
        }
    }
}
