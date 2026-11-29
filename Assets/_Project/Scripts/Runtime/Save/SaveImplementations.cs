using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using Vaultbreakers.Core.Save;

namespace Vaultbreakers.Runtime.Save
{
    /// <summary>
    /// Serializer choice (ranked):
    ///  1. Newtonsoft.Json (com.unity.nuget.newtonsoft-json) – handles dictionaries, polymorphism, nullable;
    ///     human-readable saves are gold for debugging player bug reports. Use with IL2CPP: keep link.xml.
    ///  2. MessagePack-CSharp – smaller/faster binary; adopt only if save size/time becomes a measured problem.
    ///  3. JsonUtility – fastest built-in but no dictionaries/polymorphism; fine for settings files only.
    ///  4. BinaryFormatter – never (insecure, obsolete, brittle across versions).
    /// </summary>
    public sealed class JsonSaveSerializer : ISaveSerializer
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore // older/newer fields don't crash loading
        };

        public byte[] Serialize<T>(T data) => Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data, Settings));
        public T Deserialize<T>(byte[] bytes) => JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(bytes), Settings);
    }

    /// <summary>PC/Steam: files under persistentDataPath, written atomically (temp file → replace).</summary>
    public sealed class FileSaveStorage : ISaveStorage
    {
        private readonly string _root;

        public FileSaveStorage(string root = null)
        {
            _root = root ?? Path.Combine(Application.persistentDataPath, "saves");
            Directory.CreateDirectory(_root);
        }

        private string PathFor(string slot) => Path.Combine(_root, slot + ".sav");

        public bool Exists(string slot) => File.Exists(PathFor(slot));
        public byte[] Read(string slot) => Exists(slot) ? File.ReadAllBytes(PathFor(slot)) : null;
        public void Delete(string slot) { if (Exists(slot)) File.Delete(PathFor(slot)); }

        public void Write(string slot, byte[] data)
        {
            string final = PathFor(slot);
            string temp = final + ".tmp";
            File.WriteAllBytes(temp, data);
            if (File.Exists(final)) File.Replace(temp, final, null);
            else File.Move(temp, final);
        }
    }

#if UNITY_SWITCH
    /// <summary>
    /// Nintendo Switch save storage. The concrete API calls come from Nintendo's SDK/Unity Switch package
    /// (available only to licensed developers, under NDA) and must not be committed to a public repo.
    /// Requirements to honour regardless of API details:
    ///  - mount the save data once at boot; write → commit explicitly; unmount on exit
    ///  - declare save data size and journal size in the application metadata up front; stay well inside them
    ///  - do not write every frame or every turn: save at natural checkpoints (end of round, returning to hub)
    ///  - show the platform-mandated "saving" indicator rules; never let the HOME menu interrupt a half write
    /// </summary>
    public sealed class SwitchSaveStorage : ISaveStorage
    {
        public bool Exists(string slot) => throw new NotImplementedException("Implement with the Switch SDK (NDA).");
        public byte[] Read(string slot) => throw new NotImplementedException();
        public void Write(string slot, byte[] data) => throw new NotImplementedException();
        public void Delete(string slot) => throw new NotImplementedException();
    }
#endif
}
