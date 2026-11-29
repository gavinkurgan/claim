using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Vaultbreakers.Runtime.Assets
{
    /// <summary>
    /// Thin, reference-counted wrapper over Addressables. Rules:
    ///  - Everything heavy (character/enemy prefabs, biome tile sets, music) is loaded by key, never hard-referenced.
    ///  - Loads happen at loading screens (biome preload by label), never mid-turn.
    ///  - Every Load is paired with a Release; ReleaseAll() runs when a match scene unloads.
    /// Group layout: one group per biome (tiles+props+enemies), one per hunter class, Shared UI, Audio_Music
    /// (streamed). All local, LZ4 compressed; no remote catalog (Switch has no patch-by-CDN path for this).
    /// </summary>
    public sealed class AssetService
    {
        private readonly Dictionary<string, AsyncOperationHandle> _handles = new Dictionary<string, AsyncOperationHandle>();

        public void Load<T>(string key, Action<T> onLoaded) where T : UnityEngine.Object
        {
            if (_handles.TryGetValue(key, out AsyncOperationHandle existing))
            {
                if (existing.IsDone) onLoaded?.Invoke(existing.Result as T);
                else existing.Completed += h => onLoaded?.Invoke(h.Result as T);
                return;
            }
            AsyncOperationHandle<T> handle = Addressables.LoadAssetAsync<T>(key);
            _handles[key] = handle;
            handle.Completed += h =>
            {
                if (h.Status != AsyncOperationStatus.Succeeded) Debug.LogError($"Addressable load failed: {key}");
                onLoaded?.Invoke(h.Result);
            };
        }

        /// <summary>Preloads everything tagged with a label (e.g. "biome_crypt") behind the loading screen.</summary>
        public AsyncOperationHandle PreloadLabel(string label)
        {
            AsyncOperationHandle handle = Addressables.LoadAssetsAsync<UnityEngine.Object>((object)label, null); // (object): avoid the IEnumerable-keys overload
            _handles["label:" + label] = handle;
            return handle;
        }

        public void Release(string key)
        {
            if (!_handles.TryGetValue(key, out AsyncOperationHandle h)) return;
            Addressables.Release(h);
            _handles.Remove(key);
        }

        public void ReleaseAll()
        {
            foreach (AsyncOperationHandle h in _handles.Values) Addressables.Release(h);
            _handles.Clear();
        }
    }
}
