// Signature stubs for the UnityEditor APIs used by Vaultbreakers editor tools (compile check only; never runs).
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class MenuItem : Attribute { public MenuItem(string itemName) { } }

    public static class AssetDatabase
    {
        public static bool IsValidFolder(string path) => throw null;
        public static string CreateFolder(string parentFolder, string newFolderName) => throw null;
        public static bool DeleteAsset(string path) => throw null;
        public static void CreateAsset(Object asset, string path) => throw null;
        public static bool Contains(Object obj) => throw null;
        public static void SaveAssets() => throw null;
        public static void Refresh() => throw null;
        public static T LoadAssetAtPath<T>(string assetPath) where T : Object => throw null;
        public static Object[] LoadAllAssetsAtPath(string assetPath) => throw null;
        public static string[] FindAssets(string filter) => throw null;
        public static string GUIDToAssetPath(string guid) => throw null;
        public static string GetAssetPath(Object assetObject) => throw null;
    }

    public static class EditorApplication { public static void Exit(int returnValue) => throw null; }
    public static class Selection { public static Object activeObject { get; set; } }
    public static class EditorUtility { public static bool DisplayDialog(string title, string message, string ok) => throw null; }

    public static class PrefabUtility
    {
        public static GameObject SaveAsPrefabAsset(GameObject instanceRoot, string assetPath) => throw null;
        public static GameObject LoadPrefabContents(string assetPath) => throw null;
        public static void UnloadPrefabContents(GameObject contentsRoot) => throw null;
        public static Object InstantiatePrefab(Object assetComponentOrGameObject) => throw null;
    }

    public class SerializedObject
    {
        public SerializedObject(Object obj) { }
        public SerializedProperty FindProperty(string propertyPath) => throw null;
        public bool ApplyModifiedPropertiesWithoutUndo() => throw null;
    }

    public class SerializedProperty
    {
        public Object objectReferenceValue { get; set; }
        public int enumValueIndex { get; set; }
        public int intValue { get; set; }
        public string stringValue { get; set; }
        public int arraySize { get; set; }
        public SerializedProperty GetArrayElementAtIndex(int index) => throw null;
        public SerializedProperty FindPropertyRelative(string relativePropertyPath) => throw null;
    }

    public class EditorBuildSettingsScene { public EditorBuildSettingsScene(string path, bool enabled) { } }
    public static class EditorBuildSettings { public static EditorBuildSettingsScene[] scenes { get; set; } }
}

namespace UnityEditor.SceneManagement
{
    public enum NewSceneSetup { EmptyScene, DefaultGameObjects }
    public enum NewSceneMode { Single, Additive }
    public enum OpenSceneMode { Single, Additive, AdditiveWithoutLoading }
    public static class EditorSceneManager
    {
        public static Scene NewScene(NewSceneSetup setup, NewSceneMode mode = NewSceneMode.Single) => throw null;
        public static bool SaveScene(Scene scene, string dstScenePath = "", bool saveAsCopy = false) => throw null;
        public static Scene OpenScene(string scenePath, OpenSceneMode mode = OpenSceneMode.Single) => throw null;
    }
}

namespace UnityEditor
{
    public class AssetImporter : UnityEngine.Object
    {
        public static AssetImporter GetAtPath(string path) => throw null;
        public void SaveAndReimport() => throw null;
    }
    public enum TextureImporterType { Default = 0, NormalMap = 1, GUI = 2, Sprite = 8, Cursor = 7, Cookie = 4, Lightmap = 6, SingleChannel = 10 }
    public enum TextureImporterCompression { Uncompressed = 0, Compressed = 1, CompressedHQ = 2, CompressedLQ = 3 }
    public sealed class TextureImporter : AssetImporter
    {
        public TextureImporterType textureType { get; set; }
        public bool alphaIsTransparency { get; set; }
        public bool mipmapEnabled { get; set; }
        public UnityEngine.FilterMode filterMode { get; set; }
        public TextureImporterCompression textureCompression { get; set; }
    }
}
