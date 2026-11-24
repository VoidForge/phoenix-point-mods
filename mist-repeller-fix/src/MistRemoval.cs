using System;
using System.Collections.Generic;
using System.Linq;
using Base.Entities.Effects;
using PhoenixPoint.Tactical;
using PhoenixPoint.Tactical.Entities;
using PhoenixPoint.Tactical.Entities.Abilities;
using PhoenixPoint.Tactical.Entities.Effects;
using PhoenixPoint.Tactical.Entities.Equipments;
using PhoenixPoint.Tactical.Levels;
using PhoenixPoint.Tactical.Levels.Mist;
using UnityEngine;

namespace MistRepellerFix
{
    /// <summary>
    /// Finds the actor's passive mist-repeller abilities and applies their effect.
    /// The start-of-turn prefix applies them through ApplyToActor. Mist voxel spawns are
    /// recorded as a per-frame bounds, and the watcher applies the same abilities to any
    /// carrier whose effect radius overlaps that bounds, so a mist bomb or hurt reaction
    /// does not leave the wearer standing in mist until the next turn.
    /// </summary>
    internal static class MistRemoval
    {
        private const string RepellerNamePart = "MistRepeller";

        private static readonly HashSet<string> LoggedDefs = new HashSet<string>(StringComparer.Ordinal);
        private static readonly object LogLock = new object();

        private static Bounds _spawnBounds;
        private static bool _hasSpawnBounds;
        private static TacticalVoxelMatrix _spawnMatrix;

        internal static void ApplyAtStartOfTurn(TacticalActor actor)
        {
            ApplyToActor(actor, deferToStartTurn: true);
        }

        internal static void ApplyToActor(TacticalActor actor, bool deferToStartTurn)
        {
            if (actor == null || actor.TacticalLevel == null)
            {
                return;
            }
            // IsActive adds the evacuated check on top of InPlay, matching the guard in
            // ApplyEffectAbility.StartTurn, which does nothing for an inactive actor.
            if (actor.IsDead || !actor.InPlay || !actor.IsActive)
            {
                return;
            }
            // A saved tactical game already contains the mist state and the will point
            // changes that were applied when the save was written. Changing them during
            // the load would apply the effect to state the save did not have.
            // IsLoadingSavedGame is IsFromSaveGame && !TurnIsPlaying, so this guard also
            // depends on the level's turn coroutine not being running yet while it restores.
            if (actor.TacticalLevel.IsLoadingSavedGame)
            {
                return;
            }

            foreach (TacticalAbility ability in actor.GetAbilities<TacticalAbility>().ToList())
            {
                ApplyEffectAbility applyAbility = ability as ApplyEffectAbility;
                if (applyAbility == null)
                {
                    continue;
                }

                try
                {
                    Consider(applyAbility, actor, deferToStartTurn);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not apply start-of-turn mist removal.", ex);
                }
            }
        }

        internal static void RecordMistSpawn(TacticalVoxel voxel)
        {
            if (voxel == null)
            {
                return;
            }

            TacticalVoxelMatrix matrix = voxel.Matrix;
            if (matrix == null)
            {
                return;
            }

            // Do not record the mist that a saved game restores. IsLoadingSavedGame is a
            // frame-time snapshot, so checking it when the voxel is restored is more
            // reliable than checking it later in the watcher.
            TacticalLevelController level = matrix.TacticalLevel;
            if (level != null && level.IsLoadingSavedGame)
            {
                return;
            }

            if (matrix != _spawnMatrix)
            {
                _spawnMatrix = matrix;
                _spawnBounds = new Bounds(voxel.Position, Vector3.zero);
                _hasSpawnBounds = true;
                return;
            }

            if (!_hasSpawnBounds)
            {
                _spawnBounds = new Bounds(voxel.Position, Vector3.zero);
                _hasSpawnBounds = true;
                return;
            }
            _spawnBounds.Encapsulate(voxel.Position);
        }

        /// <summary>
        /// Runs once per frame from the watcher. The whole frame's mist spawns become one
        /// bounds, so a bomb that creates hundreds of voxels causes one pass over the
        /// actors and at most one effect application per repeller, not one per voxel.
        /// </summary>
        internal static void SweepSpawnsIfPending()
        {
            if (!_hasSpawnBounds)
            {
                return;
            }

            Bounds spawns = _spawnBounds;
            TacticalVoxelMatrix matrix = _spawnMatrix;
            _spawnBounds = default(Bounds);
            _spawnMatrix = null;
            _hasSpawnBounds = false;

            // A single voxel produces a zero-size bounds. Give the broad phase a small
            // margin; the effect still does the exact radius and line-of-sight test.
            spawns.Expand(0.1f);

            if (matrix == null)
            {
                return;
            }
            TacticalLevelController level = matrix.TacticalLevel;
            if (level == null || level.IsLoadingSavedGame || level.Map == null)
            {
                return;
            }

            foreach (TacticalActor actor in level.Map.GetActors<TacticalActor>())
            {
                if (actor == null || actor.IsDead || !actor.InPlay || !actor.IsActive)
                {
                    continue;
                }

                try
                {
                    ApplyAura(actor, spawns);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not apply immediate mist removal.", ex);
                }
            }
        }

        /// <summary>
        /// Applies the repeller to an actor when the effect's own radius overlaps the mist
        /// spawned this frame. The effect's radius is the same field the normal effect uses;
        /// application conditions and line-of-sight are handled inside Effect.Apply.
        /// </summary>
        private static void ApplyAura(TacticalActor actor, Bounds spawns)
        {
            foreach (TacticalAbility ability in actor.GetAbilities<TacticalAbility>().ToList())
            {
                try
                {
                    ApplyEffectAbility applyAbility = ability as ApplyEffectAbility;
                    if (applyAbility == null)
                    {
                        continue;
                    }

                    ApplyEffectAbilityDef def = applyAbility.ApplyEffectAbilityDef;
                    if (def == null || !IsMistRepeller(applyAbility, def))
                    {
                        continue;
                    }

                    RemoveTacticalVoxelEffectDef remove = def.EffectDef as RemoveTacticalVoxelEffectDef;
                    if (remove == null || remove.Radius <= 0f)
                    {
                        continue;
                    }

                    Bounds aura = new Bounds(actor.Pos, Vector3.one * (remove.Radius * 2f));
                    if (!aura.Intersects(spawns))
                    {
                        continue;
                    }

                    Apply(applyAbility, def);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not evaluate an immediate mist removal ability.", ex);
                }
            }
        }

        private static void Consider(ApplyEffectAbility ability, TacticalActor actor, bool deferToStartTurn)
        {
            ApplyEffectAbilityDef def = ability.ApplyEffectAbilityDef;
            if (def == null || !IsMistRepeller(ability, def))
            {
                return;
            }

            if (deferToStartTurn && def.ApplyOnStartTurn && WillApplyOnStartTurn(ability, actor))
            {
                // The game applies this ability itself in the same StartTurn, before
                // ApplyMistEffects. TFTV's Aspida repeller is such a clone. If the game's
                // own conditions are not met (turn not playing, no valid target), apply it
                // here instead, because the game will skip it.
                return;
            }

            Apply(ability, def);
        }

        /// <summary>
        /// True for a passive mist-removal ability that belongs to the Mist Repeller.
        /// Active abilities are left alone: a mist-removal action the player triggers on
        /// the ability bar must not fire for free at turn start. Requiring the repeller
        /// item or name keeps other mist abilities, such as the Mist Breather personal
        /// perk, on their normal trigger.
        /// </summary>
        internal static bool IsMistRepeller(ApplyEffectAbility ability, ApplyEffectAbilityDef def)
        {
            if (!RemovesMist(def))
            {
                return false;
            }

            TacticalItem item = ability.Source as TacticalItem;
            if (item != null
                && item.TacticalItemDef != null
                && MentionsRepeller(item.TacticalItemDef.name))
            {
                return true;
            }

            if (MentionsRepeller(def.name))
            {
                return true;
            }

            return def.EffectDef != null && MentionsRepeller(def.EffectDef.name);
        }

        private static bool RemovesMist(ApplyEffectAbilityDef def)
        {
            if (def == null || def.Active || def.EffectDef == null)
            {
                return false;
            }

            RemoveTacticalVoxelEffectDef remove = def.EffectDef as RemoveTacticalVoxelEffectDef;
            return remove != null && (remove.VoxelsToRemove & TacticalVoxelType.Mist) != 0;
        }

        /// <summary>
        /// Mirrors the guard in ApplyEffectAbility.StartTurn: the ability applies itself
        /// only when the turn is playing and it has a valid target.
        /// </summary>
        private static bool WillApplyOnStartTurn(ApplyEffectAbility ability, TacticalActor actor)
        {
            return actor.TacticalLevel != null
                && actor.TacticalLevel.TurnIsPlaying
                && ability.HasValidTargets;
        }

        private static bool MentionsRepeller(string name)
        {
            return !string.IsNullOrEmpty(name)
                && name.IndexOf(RepellerNamePart, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void Apply(ApplyEffectAbility ability, ApplyEffectAbilityDef def)
        {
            TacticalActorBase actor = ability.TacticalActorBase;
            if (actor == null || ability.Repo == null)
            {
                return;
            }

            List<EffectTarget> targets = GetEffectTargets(ability, def, actor);
            for (int i = 0; i < targets.Count; i++)
            {
                Effect.Apply(ability.Repo, def.EffectDef, targets[i], actor);
            }

            LogOnce(def);
        }

        /// <summary>
        /// Mirrors ApplyEffectAbility.GetEffectTargets. A passive ability applied on move
        /// targets the actor itself; another ability uses its normal targets.
        /// </summary>
        private static List<EffectTarget> GetEffectTargets(
            ApplyEffectAbility ability,
            ApplyEffectAbilityDef def,
            TacticalActorBase actor)
        {
            if (def.ApplyOnMove && !def.Active && !def.ApplyToAllTargets)
            {
                return new List<EffectTarget>(1) { TacUtil.GetActorEffectTarget(actor) };
            }

            List<EffectTarget> targets = new List<EffectTarget>();
            foreach (TacticalAbilityTarget target in ability.GetTargets())
            {
                targets.Add(target.ToEffectTarget());
            }
            return targets;
        }

        private static void LogOnce(ApplyEffectAbilityDef def)
        {
            string key = def.name ?? string.Empty;
            lock (LogLock)
            {
                if (!LoggedDefs.Add(key))
                {
                    return;
                }
            }
            Log.Info("Requested mist removal with " + key + ".");
        }
    }
}