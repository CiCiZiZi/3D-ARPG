using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using Object = UnityEngine.Object;
using static Game.Editor.Stage1WhiteboxSetupMenu;

namespace Game.Editor
{
    internal sealed class Stage4StaticAssetImporter
    {
        internal const string ImportFolder = "Library/Stage4Import/";

        internal const string ManifestPath = ImportFolder + "static-models.json";

        internal const string ArtFolder = "Assets/Art/Stage4/";

        private static readonly string[] ModelKeys =
        {
            "bloodRustedSword", "shatteredSun", "shortBow", "woodenShield", "glacialGreatshield", "simpleTorch",
            "copperPickaxe", "copperWoodcuttersAxe", "copperShovel", "smallChest", "cerimWhisper", "ladder",
            "copperOre", "cuttableTree", "digSpot"
        };

        private static readonly Regex JsonStrings = new Regex(@"""(?<name>(?:[^""\\]|\\.)*)""(?<separator>\s*:)?");

        private static readonly Dictionary<string, string> JsonFields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Schema", "_schema" },
            { "Models", "_models" },
            { "Icons", "_icons" },
            { "StableAssetKey", "_key" },
            { "Units", "_units" },
            { "Axis", "_axis" },
            { "Mesh", "_mesh" },
            { "Textures", "_textures" },
            { "FallbackCode", "_fallback" },
            { "Socket", "_socket" },
            { "Position", "_position" },
            { "Euler", "_euler" },
            { "Texture", "_texture" },
            { "File", "_file" },
            { "CAB", "_cab" },
            { "PathID", "_pathId" },
            { "SHA256", "_sourceHash" },
            { "ExportSHA256", "_exportHash" },
            { "Channel", "_channel" },
            { "Positions", "_positions" },
            { "Normals", "_normals" },
            { "Tangents", "_tangents" },
            { "UV", "_uv" },
            { "Submeshes", "_submeshes" },
            { "Triangles", "_triangles" },
            { "Material", "_material" }
        };

        private readonly Dictionary<string, ModelEntry> _models = new Dictionary<string, ModelEntry>(StringComparer.Ordinal);

        private readonly Dictionary<string, IconEntry> _icons = new Dictionary<string, IconEntry>(StringComparer.Ordinal);

        private readonly Manifest _manifest;

        internal Stage4StaticAssetImporter()
        {
            if (!File.Exists(ManifestPath))
            {
                throw new FileNotFoundException("先运行 Tools/Stage4/extract_static_models.py。", ManifestPath);
            }

            _manifest = ReadJson<Manifest>(ManifestPath);
            if (_manifest == null || _manifest.Schema != 1 || _manifest.Models == null || _manifest.Icons == null)
            {
                throw new InvalidDataException("Stage 4 静态导入需要 Schema 1。");
            }

            ValidateModels();
            ValidateIcons();
        }

        internal void Import()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                throw new InvalidOperationException("未找到 Universal Render Pipeline/Lit。");
            }

            EnsureFolder(ArtFolder + "Icons");
            foreach (IconEntry icon in _manifest.Icons)
            {
                ImportTexture(icon.Texture, IconPath(icon.Key), TextureImporterType.Sprite);
            }

            foreach (ModelEntry model in _manifest.Models)
            {
                ImportModel(model, shader);
            }
        }

        internal ModelEntry Model(string key) => _models[key];

        internal FileRecord Icon(string key) => _icons[key].Texture;

        internal static string ViewPath(string key) => ArtFolder + "Static/" + key + "/View.prefab";

        internal static string IconPath(string key) => ArtFolder + "Icons/" + key + ".png";

        internal static string HashFile(string path)
        {
            using var algorithm = SHA256.Create();
            using FileStream stream = File.OpenRead(path);
            return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private void ValidateModels()
        {
            foreach (ModelEntry model in _manifest.Models)
            {
                if (model.Schema != 1 || Array.IndexOf(ModelKeys, model.Key) < 0 || !_models.TryAdd(model.Key, model)
                    || model.Units != "m" || model.Axis != "UnityLeftHanded" || model.Textures == null)
                {
                    throw new InvalidDataException("无效或重复的静态模型：" + model.Key);
                }

                VerifyFile(model.Mesh, ".json", model.Fallback);
                MeshData data = ReadMesh(model);
                data.Validate(model.Key);
                var channels = new HashSet<string>(StringComparer.Ordinal);
                foreach (TextureSource texture in model.Textures)
                {
                    if ((texture.Channel is not ("Albedo" or "Normal" or "Mask")) || !channels.Add(texture.Channel))
                    {
                        throw new InvalidDataException("无效或重复的静态材质通道：" + model.Key);
                    }

                    VerifyFile(texture, ".png", model.Fallback);
                }
            }

            if (_models.Count != ModelKeys.Length)
            {
                throw new InvalidDataException("静态模型清单未覆盖全部稳定键。");
            }
        }

        private void ValidateIcons()
        {
            foreach (IconEntry icon in _manifest.Icons)
            {
                if (icon.Schema != 1 || !Stage4ItemAssets.ContainsKey(icon.Key) || !_icons.TryAdd(icon.Key, icon))
                {
                    throw new InvalidDataException("无效或重复的图标：" + icon.Key);
                }

                VerifyFile(icon.Texture, ".png", icon.Fallback);
            }

            if (_icons.Count != Stage4ItemAssets.ItemCount)
            {
                throw new InvalidDataException("图标未覆盖全部物品。");
            }
        }

        private static void VerifyFile(FileRecord record, string extension, string fallback)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.File) || Path.IsPathRooted(record.File)
                || !record.File.EndsWith(extension, StringComparison.Ordinal))
            {
                throw new InvalidDataException("静态导入路径无效。");
            }

            string root = Path.GetFullPath(ImportFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(root, record.File));
            bool hasSource = !string.IsNullOrEmpty(record.Cab) && record.PathId != 0 && record.SourceHash?.Length == 64;
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)
                || HashFile(path) != record.ExportHash || (string.IsNullOrEmpty(fallback) && !hasSource))
            {
                throw new InvalidDataException("静态中间文件或来源摘要无效：" + record.File);
            }

            if (extension == ".png")
            {
                using FileStream image = File.OpenRead(path);
                if (image.ReadByte() != 0x89 || image.ReadByte() != 'P' || image.ReadByte() != 'N' || image.ReadByte() != 'G')
                {
                    throw new InvalidDataException("无效的 PNG：" + record.File);
                }
            }
        }

        private static T ReadJson<T>(string path)
        {
            string source = File.ReadAllText(path);
            string unityJson = JsonStrings.Replace(source, match =>
            {
                Group separator = match.Groups["separator"];
                if (separator.Success && JsonFields.TryGetValue(match.Groups["name"].Value, out string field))
                {
                    return "\"" + field + "\"" + separator.Value;
                }

                return match.Value;
            });
            return JsonUtility.FromJson<T>(unityJson);
        }

        internal static MeshData ReadMesh(ModelEntry entry)
        {
            return ReadJson<MeshData>(ImportFolder + entry.Mesh.File)
                ?? throw new InvalidDataException("无法读取网格：" + entry.Key);
        }

        private static void ImportModel(ModelEntry model, Shader shader)
        {
            string folder = ArtFolder + "Static/" + model.Key;
            EnsureFolder(folder);
            MeshData data = ReadMesh(model);
            Mesh mesh = ImportMesh(folder + "/Mesh.asset", data);
            Texture2D albedo = null;
            Texture2D normal = null;
            Texture2D mask = null;
            foreach (TextureSource channel in model.Textures)
            {
                TextureImporterType type = channel.Channel == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                Texture2D texture = ImportTexture(channel, folder + "/" + channel.Channel + ".png", type, channel.Channel == "Albedo");
                switch (channel.Channel)
                {
                    case "Albedo":
                        albedo = texture;
                        break;
                    case "Normal":
                        normal = texture;
                        break;
                    case "Mask":
                        mask = texture;
                        break;
                }
            }

            var materials = new Material[mesh.subMeshCount];
            for (int index = 0; index < materials.Length; index++)
            {
                int number = data.Submeshes[index].Material;
                string suffix = number == 0 ? "" : "_" + number;
                materials[index] = ImportMaterial(folder + "/Material" + suffix + ".mat", shader, albedo, normal, mask);
            }

            SaveView(model.Key, mesh, materials);
        }

        private static Mesh ImportMesh(string path, MeshData data)
        {
            var mesh = new Mesh { name = "Mesh", indexFormat = data.Positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = data.Positions;
            mesh.uv = data.UV;
            mesh.subMeshCount = data.Submeshes.Length;
            for (int index = 0; index < mesh.subMeshCount; index++)
            {
                mesh.SetTriangles(data.Submeshes[index].Triangles, index);
            }

            if (data.Normals.Length == 0)
            {
                mesh.RecalculateNormals();
            }
            else
            {
                mesh.normals = data.Normals;
            }

            if (data.Tangents.Length > 0)
            {
                mesh.tangents = data.Tangents;
            }
            else if (data.UV.Length > 0)
            {
                mesh.RecalculateTangents();
            }

            mesh.RecalculateBounds();
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        private static Texture2D ImportTexture(FileRecord source, string path, TextureImporterType type, bool srgb = true)
        {
            if (!File.Exists(path) || HashFile(path) != source.ExportHash)
            {
                File.Copy(ImportFolder + source.File, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            bool sprite = type == TextureImporterType.Sprite;
            if (importer.textureType != type || importer.sRGBTexture != srgb || importer.mipmapEnabled == sprite
                || importer.textureCompression != TextureImporterCompression.Uncompressed || importer.npotScale != TextureImporterNPOTScale.None
                || (sprite && importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.mipmapEnabled = !sprite;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                if (sprite)
                {
                    importer.spriteImportMode = SpriteImportMode.Single;
                }

                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material ImportMaterial(string path, Shader shader, Texture2D albedo, Texture2D normal, Texture2D mask)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", mask);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", mask != null ? 1f : 0.35f);
            SetKeyword(material, "_NORMALMAP", normal != null);
            SetKeyword(material, "_METALLICSPECGLOSSMAP", mask != null);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled)
            {
                material.EnableKeyword(keyword);
            }
            else
            {
                material.DisableKeyword(keyword);
            }
        }

        private static void SaveView(string key, Mesh mesh, Material[] materials)
        {
            string path = ViewPath(key);
            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            GameObject root = existing ? PrefabUtility.LoadPrefabContents(path) : new GameObject(key);
            try
            {
                if (!root.TryGetComponent(out MeshFilter filter))
                {
                    filter = root.AddComponent<MeshFilter>();
                }

                filter.sharedMesh = mesh;
                if (!root.TryGetComponent(out MeshRenderer renderer))
                {
                    renderer = root.AddComponent<MeshRenderer>();
                }

                renderer.sharedMaterials = materials;
                if (key == "simpleTorch")
                {
                    GameObject node = Stage4AssetSetupMenu.Child(root.transform, "TorchLight");
                    node.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                    if (!node.TryGetComponent(out Light light))
                    {
                        light = node.AddComponent<Light>();
                    }

                    light.type = LightType.Point;
                    light.range = 6f;
                    light.intensity = 1.5f;
                    light.useColorTemperature = true;
                    light.colorTemperature = 3000f;
                    light.enabled = false;
                }

                Stage4AssetSetupMenu.SavePrefab(root, path);
            }
            finally
            {
                if (existing)
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                else
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        [Serializable]
        private sealed class Manifest
        {
            [SerializeField] private int _schema;

            [SerializeField] private ModelEntry[] _models;
            [SerializeField] private IconEntry[] _icons;

            internal int Schema => _schema;

            internal ModelEntry[] Models => _models;

            internal IconEntry[] Icons => _icons;
        }

        [Serializable]
        internal sealed class ModelEntry
        {
            [SerializeField] private int _schema;

            [SerializeField] private string _key;
            [SerializeField] private string _units;

            [SerializeField] private string _axis;
            [SerializeField] private FileRecord _mesh;

            [SerializeField] private TextureSource[] _textures;
            [SerializeField] private string _fallback;

            [SerializeField] private string _socket;
            [SerializeField] private Vector3 _position;

            [SerializeField] private Vector3 _euler;

            internal int Schema => _schema;

            internal string Key => _key;

            internal string Units => _units;

            internal string Axis => _axis;

            internal FileRecord Mesh => _mesh;

            internal TextureSource[] Textures => _textures;

            internal string Fallback => _fallback;

            internal string Socket => _socket;

            internal Vector3 Position => _position;

            internal Vector3 Euler => _euler;
        }

        [Serializable]
        private sealed class IconEntry
        {
            [SerializeField] private int _schema;

            [SerializeField] private string _key;
            [SerializeField] private FileRecord _texture;

            [SerializeField] private string _fallback;

            internal int Schema => _schema;

            internal string Key => _key;

            internal FileRecord Texture => _texture;

            internal string Fallback => _fallback;
        }

        [Serializable]
        internal class FileRecord
        {
            [SerializeField] private string _file;

            [SerializeField] private string _cab;
            [SerializeField] private long _pathId;

            [SerializeField] private string _sourceHash;
            [SerializeField] private string _exportHash;

            internal string File => _file;

            internal string Cab => _cab;

            internal long PathId => _pathId;

            internal string SourceHash => _sourceHash;

            internal string ExportHash => _exportHash;
        }

        [Serializable]
        internal sealed class TextureSource : FileRecord
        {
            [SerializeField] private string _channel;

            internal string Channel => _channel;
        }

        [Serializable]
        internal sealed class MeshData
        {
            [SerializeField] private Vector3[] _positions;

            [SerializeField] private Vector3[] _normals;
            [SerializeField] private Vector4[] _tangents;

            [SerializeField] private Vector2[] _uv;
            [SerializeField] private Submesh[] _submeshes;

            internal Vector3[] Positions => _positions;

            internal Vector3[] Normals => _normals;

            internal Vector4[] Tangents => _tangents;

            internal Vector2[] UV => _uv;

            internal Submesh[] Submeshes => _submeshes;

            internal void Validate(string key)
            {
                if (_positions == null || _positions.Length == 0 || _submeshes == null || _submeshes.Length == 0
                    || !MatchesVertexCount(_normals) || !MatchesVertexCount(_tangents) || !MatchesVertexCount(_uv))
                {
                    throw new InvalidDataException("网格通道无效：" + key);
                }

                foreach (Submesh submesh in _submeshes)
                {
                    if (submesh.Material < 0 || submesh.Triangles == null || submesh.Triangles.Length % 3 != 0)
                    {
                        throw new InvalidDataException("网格子材质或三角形无效：" + key);
                    }

                    foreach (int index in submesh.Triangles)
                    {
                        if ((uint)index >= _positions.Length)
                        {
                            throw new InvalidDataException("网格顶点索引越界：" + key);
                        }
                    }
                }
            }

            private bool MatchesVertexCount<T>(T[] channel)
            {
                return channel != null && (channel.Length == 0 || channel.Length == _positions.Length);
            }
        }

        [Serializable]
        internal sealed class Submesh
        {
            [SerializeField] private int[] _triangles;

            [SerializeField] private int _material;

            internal int[] Triangles => _triangles;

            internal int Material => _material;
        }
    }
}
