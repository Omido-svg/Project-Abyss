using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace ProjectAbyss.Rendering.Editor
{
    /// <summary>Keeps the native passes on the same UnityPerMaterial layout as the Shader Graph forward pass.</summary>
    internal sealed class PA_GraphMaterialLayoutImporter : AssetPostprocessor
    {
        private const string Shaders = "Assets/ProjectAbyss/Rendering/Shaders/";
        private const string SharedPasses = Shaders + "Passes/PA_ToonSharedPasses.hlsl";
        private static readonly string[] Tiers = { "Character_High", "Character_Lite", "Environment" };
        private static readonly Regex MaterialBuffer = new(@"CBUFFER_START\(UnityPerMaterial\)[\s\S]*?CBUFFER_END");
        private static readonly Regex FloatDeclaration = new(@"^\s*(float[1-4]?)\s+(\w+)\s*;", RegexOptions.Multiline);
        private static readonly MethodInfo GetShaderPassSource = typeof(ShaderUtil).GetMethod(
            "GetShaderPassSourceCode", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { typeof(Shader), typeof(int), typeof(int) }, null);
        private static bool pending;

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (pending || !imported.Any(path => path == SharedPasses || Tiers.Any(tier => path == GraphPath(tier))))
                return;

            pending = true;
            EditorApplication.delayCall += RefreshLayouts;
        }

        [MenuItem("Tools/Project Abyss/Rendering/Synchronize Graph Material Layouts")]
        private static void RefreshLayouts()
        {
            pending = false;
            try
            {
                string legacyBuffer = ReadBuffer(File.ReadAllText(SharedPasses), SharedPasses);
                foreach (string tier in Tiers)
                    Synchronize(tier, legacyBuffer);
            }
            catch (Exception exception)
            {
                Debug.LogError($"Project Abyss could not synchronize Shader Graph pass material layouts. {exception.GetBaseException().Message}");
            }
        }

        private static void Synchronize(string tier, string legacyBuffer)
        {
            string graphPath = GraphPath(tier);
            Shader graph = AssetDatabase.LoadAssetAtPath<Shader>(graphPath);
            if (graph == null || GetShaderPassSource == null)
                throw new InvalidOperationException($"Unable to read the compiled forward pass at {graphPath}.");

            using (var preview = new TemporaryMaterial(graph))
            {
                int pass = preview.Value.FindPass("Universal Forward");
                if (pass < 0)
                    throw new InvalidOperationException($"Universal Forward is missing in {graphPath}.");

                // All three graphs use the first URP subshader. Query the pass by name to detect target changes.
                string source = (string)GetShaderPassSource.Invoke(null, new object[] { graph, 0, pass });
                string graphBuffer = ReadBuffer(source, graphPath);
                string synchronized = ComposeLayout(tier, graphBuffer, legacyBuffer);
                string output = Shaders + "GraphPasses/PA_Graph_" + tier + ".Material.hlsl";
                if (File.Exists(output) && File.ReadAllText(output).Replace("\r\n", "\n") == synchronized)
                    return;

                File.WriteAllText(output, synchronized, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(output);
            }
        }

        private static string ComposeLayout(string tier, string graphBuffer, string legacyBuffer)
        {
            var names = FloatDeclaration.Matches(graphBuffer).Cast<Match>().Select(m => m.Groups[2].Value).ToHashSet();
            var output = new StringBuilder();
            output.Append("// Generated from the compiled SG_PA_").Append(tier).Append(" forward pass.\n");
            output.Append("#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"\n");
            output.Append("#include \"Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl\"\n\n");
            output.Append(graphBuffer).Append('\n');

            var unused = FloatDeclaration.Matches(legacyBuffer).Cast<Match>().Where(m => !names.Contains(m.Groups[2].Value)).ToArray();
            if (unused.Length > 0)
            {
                output.Append("\n// Shared HLSL references features that are inactive in this tier.\n");
                foreach (Match declaration in unused)
                    output.Append("static const ").Append(declaration.Groups[1].Value).Append(' ')
                        .Append(declaration.Groups[2].Value).Append(" = 0;\n");
            }

            return output.ToString();
        }

        private static string ReadBuffer(string source, string asset)
        {
            Match match = MaterialBuffer.Match((source ?? string.Empty).Replace("\r\n", "\n"));
            if (!match.Success)
                throw new InvalidOperationException($"UnityPerMaterial was not found in {asset}.");

            return match.Value;
        }

        private static string GraphPath(string tier) => Shaders + "Graphs/SG_PA_" + tier + ".shadergraph";

        private sealed class TemporaryMaterial : IDisposable
        {
            public readonly Material Value;

            public TemporaryMaterial(Shader shader) => Value = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

            public void Dispose() => UnityEngine.Object.DestroyImmediate(Value);
        }
    }
}

