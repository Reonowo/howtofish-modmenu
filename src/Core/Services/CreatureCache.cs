using System.Collections.Generic;
using HowToFish.ModMenu.Aim;
using UnityEngine;

namespace HowToFish.ModMenu.Core.Services;

public sealed class CreatureInfo
{
    public Creature Creature;
    public Transform Transform;
    public Vector3 AimPoint;      // rig.worldcenterofmass, falling back to transform.position
    public Vector3 RawVelocity;   // item.fakeworldvelocity, unsmoothed - the consumer smooths
    public float Distance;
    public float HealthFraction;
    public bool IsBoss;
}

// mirrors playercache's shape: interval rescan of itemmanager.items, cheap per-frame liveness,
// aim-point, velocity and health refresh in between
public static class CreatureCache
{
    private const float RescanInterval = 0.5f;

    private static readonly List<CreatureInfo> _live = new List<CreatureInfo>();
    private static readonly HashSet<Creature> _seen = new HashSet<Creature>();
    private static float _nextScan;

    // the boss maximum is versioned by boss identity and spawn tick rather than read live, for the
    // reasons in refreshbossmaximum
    private static Creature _bossOwner;
    private static uint _bossGeneration;
    private static int _bossMaxHp;

    public static IReadOnlyList<CreatureInfo> Live => _live;

    public static void Tick()
    {
        if (!GameContext.IsInGame)
        {
            if (_live.Count > 0)
            {
                _live.Clear();
                _seen.Clear();
            }
            return;
        }
        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + RescanInterval;
            Rescan();
        }
        RefreshPerFrame();
    }

    private static void Rescan()
    {
        _live.Clear();
        _seen.Clear();
        foreach (var item in ItemManager.Items.Values)
        {
            // items is keyed by transform and itemmanager.add inserts one entry per world collider
            // plus one for the root, so a multi-collider creature turns up several times. the
            // shipped assist gets away with that because it is a pure arg-min; a candidate list
            // does not, and one creature would occupy several rows of the overlay
            var creature = item != null ? item.Creature : null;
            if (!IsLive(creature) || !_seen.Add(creature))
                continue;
            _live.Add(new CreatureInfo { Creature = creature, Transform = creature.transform });
        }
    }

    private static void RefreshPerFrame()
    {
        RefreshBossMaximum();
        var camera = GameContext.MainCamera;
        var origin = camera != null ? camera.transform.position : Vector3.zero;
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var info = _live[i];
            if (!IsLive(info.Creature))
            {
                _live.RemoveAt(i);  // consumers never see a dead reference mid-interval
                continue;
            }
            var creature = info.Creature;
            var rig = creature.Rig;
            info.AimPoint = rig != null ? rig.worldCenterOfMass : creature.transform.position;
            info.RawVelocity = creature.FakeWorldVelocity;
            info.Distance = Vector3.Distance(origin, info.AimPoint);
            info.IsBoss = creature.BossType != BossType.None;

            // the maintained maximum belongs to one boss instance, so it is only applied to that
            // instance; anything else falls back to the recomputation
            var maintained = 0;
            var fallback = 0;
            if (info.IsBoss)
            {
                maintained = ReferenceEquals(creature, _bossOwner) ? _bossMaxHp : 0;
                fallback = BossManager.GetBossMaxHp(creature.MaxHp, creature.BossHpMultiplier);
            }
            info.HealthFraction = TargetScoring.HealthFraction(creature.Hp,
                TargetScoring.EffectiveMaxHp(creature.MaxHp, info.IsBoss, maintained, fallback));
        }
    }

    // bossmanager.bossmaxhp ratchets (updatebossmaxhp returns early when the synced value already
    // exceeds the recomputed one) and onbossremoved leaves it at the departed boss's value, while a
    // syncvar written unchanged raises no onchange at all. so the cache is versioned by boss
    // identity plus spawn tick rather than trusting change notification to fire
    private static void RefreshBossMaximum()
    {
        var boss = BossManager.Boss;
        if (!ReferenceEquals(boss, _bossOwner) || BossManager.BossSpawnTick != _bossGeneration)
        {
            _bossOwner = boss;
            _bossGeneration = BossManager.BossSpawnTick;
            _bossMaxHp = 0;
        }
        if (boss == null)
            return;

        var synced = BossManager.BossMaxHp;
        if (synced <= 0)
            return;
        if (_bossMaxHp == 0)
        {
            // adopt only once the synced value matches what this boss was initialised to: that is
            // how a value left over from the previous boss is told apart from a propagated one
            if (synced == BossManager.GetBossMaxHp(boss.MaxHp, boss.BossHpMultiplier))
                _bossMaxHp = synced;
            return;
        }
        // within one generation the maintained maximum only ever ratchets up, as players join
        if (synced > _bossMaxHp)
            _bossMaxHp = synced;
    }

    // the game's own liveness test, copied from playeraimassist.isalivecreature
    private static bool IsLive(Creature creature)
        => creature != null && creature.isActiveAndEnabled && !creature.IsDeinitializing && !creature.IsDead;
}
