using System.IO;
using UnityEditor;
using UnityEngine;

namespace VelocityX.EditorTools
{
    /// <summary>Saves generated meshes as sub-assets of one file so scenes and prefabs can reference them.</summary>
    public class VXMeshStore
    {
        readonly string path;
        readonly Object root;
        int count;

        public VXMeshStore(string assetPath)
        {
            path = assetPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.DeleteAsset(path);
            var container = new Mesh { name = "_" + Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(container, path);
            root = container;
        }

        public Mesh Add(Mesh m)
        {
            if (m == null) return null;
            m.name = string.IsNullOrEmpty(m.name) ? "Mesh" + count : m.name;
            count++;
            AssetDatabase.AddObjectToAsset(m, root);
            return m;
        }

        public void Save()
        {
            EditorUtility.SetDirty(root);
            AssetDatabase.SaveAssets();
        }
    }
}
