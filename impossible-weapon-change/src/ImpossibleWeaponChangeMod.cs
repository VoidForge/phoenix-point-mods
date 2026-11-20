using System;
using System.Collections.Generic;
using System.IO;
using Base.Core;
using Base.Defs;
using Base.Levels;
using Newtonsoft.Json;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.Game;
using PhoenixPoint.Modding;

namespace ImpossibleWeaponChange
{
    /// <summary>
    /// Restores the six ancient-tech ("impossible") weapons after TFTV has
    /// changed them, or applies the values from ImpossibleWeapons.json.
    ///
    /// The mod is deliberately independent of TFTV.dll: it finds the weapons by
    /// def name or GUID and writes the same fields TFTV writes. That means it
    /// also works when TFTV is absent, and an incompatible future TFTV can only
    /// win until the next application, never crash the mod.
    /// </summary>
    public sealed class ImpossibleWeaponChangeMod : ModMain
    {
        private const string CustomFileName = "ImpossibleWeapons.json";

        private ImpossibleWeaponConfig _settings;
        private List<WeaponSpec> _customSpecs;
        private DateTime _customWriteTimeUtc;
        private string _lastLoadError;

        public override bool CanSafelyDisable
        {
            get { return false; }
        }

        internal ImpossibleWeaponConfig Settings
        {
            get { return _settings; }
        }

        public override void OnModEnabled()
        {
            Log.Logger = Logger;
            _settings = Config as ImpossibleWeaponConfig;
            if (_settings == null)
            {
                Log.Error("The mod has no Config instance; the mode dropdown cannot work. Vanilla stats will be used.");
            }

            ApplyStats("mod enabled");
            ScheduleDeferredApply();
        }

        public override void ApplyDefRepoPatches(DefRepository defRepo)
        {
            ApplyStats("def repository patched", defRepo);
            ScheduleDeferredApply();
        }

        public override void OnLevelStart(Level level)
        {
            ApplyStats("level start");
        }

        public override void OnConfigChanged()
        {
            ApplyStats("config changed");
            ScheduleDeferredApply();
        }

        internal void ApplyDeferredNow()
        {
            ApplyStats("deferred apply after the other mods' level-start hooks");
        }

        internal void ScheduleDeferredApply()
        {
            try
            {
                if (ModGO == null)
                {
                    ApplyDeferredNow();
                    return;
                }

                DeferredApply runner = ModGO.GetComponent<DeferredApply>();
                if (runner == null)
                {
                    runner = ModGO.AddComponent<DeferredApply>();
                }

                runner.Schedule(this);
            }
            catch (Exception ex)
            {
                Log.Error("Could not schedule the deferred weapon stat pass.", ex);
            }
        }

        private void ApplyStats(string reason, DefRepository repo = null)
        {
            try
            {
                if (repo == null)
                {
                    repo = GameUtl.GameComponent<DefRepository>();
                }

                SharedData shared = GameUtl.GameComponent<SharedData>();
                if (repo == null || shared == null)
                {
                    return;
                }

                PhoenixGame game = GameUtl.GameComponent<PhoenixGame>();
                if (game != null && game.SaveManager != null && !game.IsLegacyOfTheAncientsDlcEnabled)
                {
                    return;
                }

                StatMode mode = _settings != null ? _settings.Mode : StatMode.Vanilla;
                List<WeaponSpec> specs;
                if (mode == StatMode.Custom)
                {
                    specs = LoadCustomSpecs();
                    if (specs == null)
                    {
                        Log.Error("Custom mode could not read " + CustomFileName
                            + "; using the built-in vanilla values instead.");
                        specs = VanillaWeaponStats.Create();
                    }
                }
                else
                {
                    specs = VanillaWeaponStats.Create();
                }

                int changed = WeaponStatPatcher.Apply(repo, shared, specs);
                if (changed > 0)
                {
                    Log.Info("Applied " + mode + " impossible weapon stats ("
                        + changed + " field(s) changed) after " + reason + ".");
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not apply impossible weapon stats after " + reason + ".", ex);
            }
        }

        private List<WeaponSpec> LoadCustomSpecs()
        {
            try
            {
                string path = GetCustomPath();
                if (path == null)
                {
                    return null;
                }

                DateTime writeTime = File.GetLastWriteTimeUtc(path);
                if (_customSpecs != null && writeTime == _customWriteTimeUtc)
                {
                    return _customSpecs;
                }

                if (!File.Exists(path))
                {
                    LogErrorOnce("Custom stats file not found: " + path);
                    return null;
                }

                string json = File.ReadAllText(path);
                WeaponFile file = JsonConvert.DeserializeObject<WeaponFile>(json);
                if (file == null || file.Weapons == null || file.Weapons.Count == 0)
                {
                    LogErrorOnce("Custom stats file has no weapons: " + path);
                    return null;
                }

                if (file.SchemaVersion != 0 && file.SchemaVersion != 1)
                {
                    Log.Info("Custom stats file uses schemaVersion " + file.SchemaVersion
                        + "; this mod understands schemaVersion 1.");
                }

                List<WeaponSpec> valid = new List<WeaponSpec>();
                foreach (WeaponSpec spec in file.Weapons)
                {
                    if (spec == null)
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(spec.Def) && string.IsNullOrEmpty(spec.Guid))
                    {
                        Log.Error("Skipping a custom weapon entry with neither def nor guid.");
                        continue;
                    }

                    valid.Add(spec);
                }

                if (valid.Count == 0)
                {
                    LogErrorOnce("Custom stats file contains no usable weapon entries: " + path);
                    return null;
                }

                _customSpecs = valid;
                _customWriteTimeUtc = writeTime;
                _lastLoadError = null;
                Log.Info("Loaded custom impossible weapon stats from " + path + ".");
                return _customSpecs;
            }
            catch (Exception ex)
            {
                LogErrorOnce("Could not read custom stats file: " + ex.Message);
                return null;
            }
        }

        private string GetCustomPath()
        {
            try
            {
                if (Instance != null && Instance.Entry != null
                    && !string.IsNullOrEmpty(Instance.Entry.Directory))
                {
                    return Path.Combine(Instance.Entry.Directory, CustomFileName);
                }
            }
            catch
            {
                // Fall through to the error below.
            }

            LogErrorOnce("The mod cannot determine its own folder, so " + CustomFileName + " cannot be read.");
            return null;
        }

        private void LogErrorOnce(string message)
        {
            if (string.Equals(_lastLoadError, message, StringComparison.Ordinal))
            {
                return;
            }

            _lastLoadError = message;
            Log.Error(message);
        }
    }
}
