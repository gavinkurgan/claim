using UnityEngine;
using Vaultbreakers.Core.Save;
using Vaultbreakers.Data;
using Vaultbreakers.Runtime.Assets;
using Vaultbreakers.Runtime.Flow;
using Vaultbreakers.Runtime.Input;
using Vaultbreakers.Runtime.Platform;
using Vaultbreakers.Runtime.Save;

namespace Vaultbreakers.Runtime.Bootstrap
{
    /// <summary>
    /// Plain container of long-lived services, created exactly once by <see cref="GameBootstrap"/>.
    /// DI strategy (ranked for a solo dev):
    ///   1. Hand-written composition root + constructor injection (this) – zero magic, zero dependencies,
    ///      compile-time safe, trivially debuggable. Fine up to ~30 services.
    ///   2. VContainer – adopt if the root gets unwieldy; fast, IL2CPP/Switch friendly.
    ///   3. Zenject/Extenject – powerful but heavy reflection, slow startup on Switch, maintenance concerns.
    ///   4. Singletons/FindObjectOfType everywhere – fastest to write, worst to test and refactor.
    /// MonoBehaviours cannot take constructor args, so they receive services via a Construct(...) method
    /// (method injection) from whoever spawns them — never by reaching into a static.
    /// </summary>
    public sealed class Services
    {
        public GameDatabase Database { get; }
        public IPlatformServices Platform { get; }
        public SaveService Saves { get; }
        public AssetService Assets { get; }
        public LocalPlayerRegistry Players { get; }

        public Services(GameDatabase db, IPlatformServices platform, SaveService saves, AssetService assets, LocalPlayerRegistry players)
        {
            Database = db;
            Platform = platform;
            Saves = saves;
            Assets = assets;
            Players = players;
        }
    }

    /// <summary>
    /// The only object in the Boot scene. Builds services, then hands control to the game-flow state machine.
    /// Execution order is forced first so nothing runs before services exist.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private GameDatabase database;
        [SerializeField] private LocalPlayerRegistry playerRegistry;

        private GameFlow _flow;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = PlatformInfo.TargetFrameRate;
            QualitySettings.vSyncCount = PlatformInfo.IsSwitch ? 1 : QualitySettings.vSyncCount;

            // Prototype path: no database asset assigned → build everything from Core.Content.LaunchContent.
            if (database == null) database = CatalogDatabaseBuilder.Build();
            database.BuildIndex();
            IPlatformServices platform = PlatformServicesFactory.Create();
            var saves = new SaveService(new JsonSaveSerializer(), platform.CreateSaveStorage());
            var services = new Services(database, platform, saves, new AssetService(), playerRegistry);

            _flow = new GameFlow(services);
            _flow.Start();
        }

        private void Update() => _flow.Tick(Time.unscaledDeltaTime);

        private void OnApplicationPause(bool paused)
        {
            // Switch HOME button / PC alt-tab: timers must not tick while the player is away.
            _flow?.SetSuspended(paused);
        }
    }
}
