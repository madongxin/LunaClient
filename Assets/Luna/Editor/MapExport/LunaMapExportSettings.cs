using System.IO;
using UnityEditor;
using UnityEngine;

namespace Luna.Editor
{
    public sealed class LunaMapExportSettings : ScriptableObject
    {
        public ulong mapTemplateId = 1001;
        public uint dataVersion = 1;
        public float aoiCellSize = 12f;
        public float navSampleStep = 1f;

        public static LunaMapExportSettings Load()
        {
            const string path = "Assets/Luna/Editor/MapExport/LunaMapExportSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<LunaMapExportSettings>(path);
            if (settings != null)
                return settings;
            settings = CreateInstance<LunaMapExportSettings>();
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "Assets/Luna/Editor/MapExport");
            AssetDatabase.CreateAsset(settings, path);
            return settings;
        }
    }
}
