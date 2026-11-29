using System;
using System.Collections.Generic;
using Vaultbreakers.Core.Familiars;
using Vaultbreakers.Core.Random;

namespace Vaultbreakers.Core.Save
{
    // ------------------------------------------------------------------ data (plain, versioned, engine-free)

    [Serializable]
    public sealed class HunterSave
    {
        public string HunterId;          // unique per character
        public string ClassId;
        public string DisplayName;
        public int Level = 1;
        public int Xp;
        public List<string> DeckCardIds = new List<string>();
        public List<string> EquippedItemIds = new List<string>(); // weapon, armor, trinket1, trinket2
        public int EquippedFamiliarIndex = -1;
        public List<string> Scars = new List<string>(); // Saga continuity: lasting injuries/boons
    }

    [Serializable]
    public sealed class SagaSave
    {
        public string CampaignId;
        public int Chapter;
        public int DifficultyTier;
        public List<string> PartyHunterIds = new List<string>();
        public List<string> StoryFlags = new List<string>();     // branching choices & NPC fates
        public List<string> SharedStashItemIds = new List<string>();
    }

    [Serializable]
    public sealed class ProfileSave
    {
        public int Version = SaveService.CurrentVersion;
        public long SavedAtUnixSeconds;
        public int Gold;
        public int RelicShards;
        public List<string> UnlockedClassIds = new List<string>();
        public List<string> UnlockedCardIds = new List<string>();
        public List<string> InventoryItemIds = new List<string>();
        public List<HunterSave> Hunters = new List<HunterSave>();
        public List<EggInstance> Eggs = new List<EggInstance>();
        public List<FamiliarInstance> Familiars = new List<FamiliarInstance>();
        public List<SagaSave> Sagas = new List<SagaSave>();
        public List<string> PityKeys = new List<string>();
        public List<int> PityMisses = new List<int>();
        public int HubUpgradeHatchery;
        public int HubUpgradeForge;
        public int HubUpgradeLibrary;
    }

    /// <summary>
    /// Mid-run suspend save. We do NOT serialize the live object graph: we store seed + rules + command log
    /// and rebuild by replaying (determinism makes this exact). Tiny, robust to refactors of runtime classes,
    /// and doubles as a replay/bug-report file. A periodic full snapshot can be added if replays get long.
    /// </summary>
    [Serializable]
    public sealed class RunSave
    {
        public int Version = SaveService.CurrentVersion;
        public ulong DungeonSeed;
        public RngState MatchRng;
        public string RulesetId;
        public List<string> SeatHunterIds = new List<string>();
        public List<string> CommandLogJson = new List<string>(); // serialized commands in order
    }

    // ------------------------------------------------------------------ abstractions (platform-specific impls live in Runtime)

    public interface ISaveSerializer
    {
        byte[] Serialize<T>(T data);
        T Deserialize<T>(byte[] bytes);
    }

    /// <summary>PC: files (atomic temp+rename). Switch: platform save-data API with explicit commit. Tests: memory.</summary>
    public interface ISaveStorage
    {
        bool Exists(string slot);
        byte[] Read(string slot);
        void Write(string slot, byte[] data); // must be atomic: never leave a half-written slot
        void Delete(string slot);
    }

    /// <summary>Upgrades a profile from Version N to N+1. Register one per format change; never edit old ones.</summary>
    public interface IProfileMigration
    {
        int FromVersion { get; }
        void Migrate(ProfileSave save);
    }

    public sealed class MemorySaveStorage : ISaveStorage
    {
        private readonly Dictionary<string, byte[]> _slots = new Dictionary<string, byte[]>();
        public bool Exists(string slot) => _slots.ContainsKey(slot);
        public byte[] Read(string slot) => _slots.TryGetValue(slot, out byte[] d) ? d : null;
        public void Write(string slot, byte[] data) => _slots[slot] = data;
        public void Delete(string slot) => _slots.Remove(slot);
    }

    public enum LoadStatus { Ok, Missing, Corrupt, RecoveredFromBackup, TooNew }

    /// <summary>
    /// Envelope = [4-byte magic][4-byte CRC32][payload]. Every write rotates the previous good save to a
    /// ".bak" slot, so a corrupt/interrupted write (power loss, Switch handheld battery death) loses one save, not all.
    /// </summary>
    public sealed class SaveService
    {
        public const int CurrentVersion = 1;
        private const uint Magic = 0x56424B31; // "VBK1"

        private readonly ISaveSerializer _serializer;
        private readonly ISaveStorage _storage;
        private readonly List<IProfileMigration> _migrations = new List<IProfileMigration>();

        public SaveService(ISaveSerializer serializer, ISaveStorage storage)
        {
            _serializer = serializer;
            _storage = storage;
        }

        public void AddMigration(IProfileMigration m) => _migrations.Add(m);

        public void Save<T>(string slot, T data)
        {
            byte[] payload = _serializer.Serialize(data);
            byte[] envelope = new byte[payload.Length + 8];
            WriteUInt(envelope, 0, Magic);
            WriteUInt(envelope, 4, Crc32(payload, 0, payload.Length));
            Buffer.BlockCopy(payload, 0, envelope, 8, payload.Length);

            if (_storage.Exists(slot)) _storage.Write(slot + ".bak", _storage.Read(slot));
            _storage.Write(slot, envelope);
        }

        public LoadStatus TryLoad<T>(string slot, out T data) where T : class
        {
            data = null;
            if (!_storage.Exists(slot)) return LoadStatus.Missing;
            if (TryDecode(_storage.Read(slot), out data)) return LoadStatus.Ok;
            if (_storage.Exists(slot + ".bak") && TryDecode(_storage.Read(slot + ".bak"), out data))
                return LoadStatus.RecoveredFromBackup;
            return LoadStatus.Corrupt;
        }

        public LoadStatus TryLoadProfile(string slot, out ProfileSave profile)
        {
            LoadStatus status = TryLoad(slot, out profile);
            if (profile == null) return status;
            if (profile.Version > CurrentVersion) { profile = null; return LoadStatus.TooNew; }
            while (profile.Version < CurrentVersion)
            {
                IProfileMigration m = null;
                for (int i = 0; i < _migrations.Count; i++)
                    if (_migrations[i].FromVersion == profile.Version) m = _migrations[i];
                if (m == null) throw new InvalidOperationException($"No migration from v{profile.Version}");
                m.Migrate(profile);
                profile.Version++;
            }
            return status;
        }

        private bool TryDecode<T>(byte[] envelope, out T data) where T : class
        {
            data = null;
            if (envelope == null || envelope.Length < 8 || ReadUInt(envelope, 0) != Magic) return false;
            if (ReadUInt(envelope, 4) != Crc32(envelope, 8, envelope.Length - 8)) return false;
            byte[] payload = new byte[envelope.Length - 8];
            Buffer.BlockCopy(envelope, 8, payload, 0, payload.Length);
            try { data = _serializer.Deserialize<T>(payload); }
            catch (Exception) { return false; }
            return data != null;
        }

        private static void WriteUInt(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        private static uint ReadUInt(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));

        private static uint[] _crcTable;
        public static uint Crc32(byte[] data, int offset, int count)
        {
            if (_crcTable == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[i] = c;
                }
                _crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = offset; i < offset + count; i++) crc = _crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }
    }
}
