using HowToFish.ModMenu.Spawn;
using UnityEngine;

namespace HowToFish.ModMenu.Core.Services;

// the game-side half of the spawner: one admission gate plus the two execution paths. the feature
// names no game type, so everything that touches item, creature, server or player lives here
public static class SpawnService
{
    // the single place an outcome is reported, so a button and a hotkey can never disagree about
    // what happened
    public static string Status { get; private set; } = string.Empty;

    // §15 open item 1: 2 s is a guess. if smoke testing shows a remote host routinely round-trips
    // slower than this, raise it. it is only when the wait is REPORTED as late - the watch itself
    // runs to the hard deadline below
    public const float PendingTimeoutSeconds = 2f;

    // when the watch is actually dropped, which is deliberately not the same moment as the warning.
    // buyitem is a reliable serverrpc and nothing cancels it: dropping the watch at 2 s does not
    // stop the spawn, so a dead variant that round-trips slower than that would arrive ALIVE with
    // nothing left watching to kill it. the buttons therefore stay inert until this deadline, which
    // also removes the window in which a later request could match the earlier request's arrival.
    // a bound is still required because buyitem's server body returns silently on every validation
    // failure (server.cs:1807) - a rejected request never arrives, so something has to end the wait
    public const float PendingHardTimeoutSeconds = 10f;

    // one call is enough because serverchangehp subtracts the whole amount and then floors
    // non-positive hp at zero. the isdead guard is what makes any LATER call a no-op; it is not
    // what makes one call sufficient
    private const int KillDamage = 999999;

    private static SpawnEntry _pendingEntry;
    private static SpawnVariant _pendingVariant;
    private static bool _pendingCreditKill;
    private static Item _pendingReplaced;   // reference identity only, never dereferenced
    private static Player _pendingPlayer;
    private static float _pendingDeadline;
    private static float _pendingHardDeadline;
    private static bool _pendingOverdueReported;

    public static bool IsPending { get; private set; }

    // server.instance IS nulled on stop (server.cs:62), so hosting is a live read, never cached
    public static bool IsHost
    {
        get
        {
            var server = Server.Instance;
            return server != null && server.IsServerInitialized;
        }
    }

    public static bool CanAct(in SpawnEntry entry, SpawnVariant variant, out string reason)
        => CanAct(entry, variant, out reason, out _);

    // takes the entry and the variant because two of its conditions are selection-dependent: the
    // boss-fight refusal must not block ordinary items, and the health requirement applies only on
    // the client path. session-wide and selection-dependent conditions are deliberately in ONE
    // gate so no call site can satisfy half of them
    public static bool CanAct(in SpawnEntry entry, SpawnVariant variant, out string reason, out Camera camera)
    {
        camera = null;
        var host = IsHost;
        // session liveness first: it is the more fundamental refusal, and it is what makes every
        // button read "not in game" at the main menu regardless of which entry is selected
        if (!SessionLiveness(host, out reason, out var me))
            return false;
        if (!SpawnRules.Allows(entry, variant, host, out reason))
            return false;
        // resolved ONCE and handed back to the caller. validating one camera and dereferencing
        // another would be a real bug, not a style point: the death camera swaps gameinfo.curcamera
        // independently of the player camera gamecontext resolves, so one can be live while the
        // other is stale or destroyed
        camera = GameContext.MainCamera;
        if (camera == null || !camera.isActiveAndEnabled)
        {
            reason = "no live camera to place the spawn in front of";
            return false;
        }
        if (!host && me.Holding.UninitializedHeldItem != null)
        {
            // buyitem's server body silently returns on this, so refuse up front rather than let
            // the pump time out with nothing to show for it
            reason = "an item is still initialising in your hands";
            return false;
        }
        if (entry.IsBoss && BossManager.Boss != null)
        {
            // initializebossfight early-returns while the slot is taken, before the ui, music,
            // event wiring and _bossmaxhp writes, so a second boss would be fully alive and hostile
            // but completely unmanaged. whether it is even damageable depends on the global
            // isimmortal flag the first boss's own script may have re-set - unmanaged is reason
            // enough, so do not reason about that flag here
            reason = "a boss fight is already active";
            return false;
        }
        reason = null;
        return true;
    }

    // the liveness subset: the conditions that must KEEP holding, as opposed to the admission
    // conditions above. task 8's pump re-checks this and NOT the whole of canact, because a client
    // boss spawn starts the very fight the boss clause refuses on
    private static bool SessionLiveness(bool host, out string reason, out Player player)
    {
        player = null;
        if (!GameContext.IsInGame)
        {
            reason = "not in game";
            return false;
        }
        // gamecontext.localplayer validates fake-null, isactiveandenabled and isspawned. the raw
        // player.localplayer field is a plain static the game never clears, so it can hold a
        // destroyed object indefinitely
        player = GameContext.LocalPlayer;
        if (player == null || player.Holding == null || player.Vitals == null)
        {
            reason = "no local player";
            return false;
        }
        if (Server.Instance == null)
        {
            reason = "no server connection";
            return false;
        }
        if (!host && player.Vitals.Health <= 0)
        {
            // buyitem validates the player's existence but not its health, while setsyncedholder
            // refuses a holder at zero health - so a spawn while dead runs to completion, leaks an
            // unowned item into the world, and never reaches our hands
            reason = "you are dead - the item would not reach your hands";
            return false;
        }
        reason = null;
        return true;
    }

    // true when the request was accepted: the host spawn happened, or (task 8) a client spawn is in
    // flight. the caller uses that to decide whether the request is worth remembering for a repeat
    public static bool Request(in SpawnEntry entry, SpawnVariant variant, float distance, bool creditKill)
    {
        if (IsPending)
        {
            // one pending spawn at a time. a queue would leave a live creature in hand longer than
            // necessary, and on the client every spawn is a hand swap, so a queue is a queue of
            // hand swaps - not obviously what anyone wants
            Status = "a spawn is already in flight";
            return false;
        }
        if (!CanAct(entry, variant, out var reason, out var camera))
        {
            Status = reason;
            return false;
        }
        // clamped at the service boundary, not in the ui: the slider's bounds are never written to
        // the cfg, so the value arriving here can be anything a text editor can type
        var safeDistance = SpawnRules.ClampDistance(distance);
        return IsHost
            ? HostSpawn(entry, variant, safeDistance, camera)
            : BeginClientSpawn(entry, variant, safeDistance, creditKill, camera);
    }

    // the hotkey's entry point. a boss reaches every player in the lobby - alive it starts the
    // fight for everyone, dead it is still a lobby-wide event - which is why the picker puts it
    // behind a two-press confirm. this path runs with the menu CLOSED, so an armed state would be
    // invisible: there is nowhere to relabel a button to "confirm?" and nowhere to show that a
    // press armed rather than acted. refusing is the honest option, and the picker still spawns
    // bosses with its confirm intact. do NOT "fix" this by arming silently
    public static bool RequestRepeat(in SpawnEntry entry, SpawnVariant variant, float distance, bool creditKill)
    {
        if (entry.IsBoss)
        {
            Status = $"respawn last will not repeat {entry.DisplayName} - a boss needs the picker's confirm";
            return false;
        }
        return Request(entry, variant, distance, creditKill);
    }

    private static bool HostSpawn(in SpawnEntry entry, SpawnVariant variant, float distance, Camera camera)
    {
        // reimplemented rather than routed through dazedcommands: usespawncommand's asdead path
        // calls creature.serverkillonspawn unguarded and nres on all 25 non-creature prefabs, and
        // usespawndripcommand nres on an unknown name
        var prefab = GameInfo.IDToItem(entry.Id);
        if (prefab == null)
        {
            Status = $"unknown item id {entry.Id}";
            return false;
        }
        var cam = camera.transform;
        var spawned = UnityEngine.Object.Instantiate(prefab, cam.position + cam.forward * distance,
            Quaternion.identity);
        // awake has run by now, so the component cache IS populated here - on the prefab it is not,
        // which is why the catalog classifies by c# type instead
        var creature = spawned.Creature;
        // both syncvar writes happen BEFORE spawn(), matching the dev console. pre-spawn writes are
        // permitted while the object is not network-initialized, and it is what makes a dead boss
        // possible at all: hp is already -1 when onstartclient runs, so initializebossfight never
        // fires and no boss ui, music or wiring appears for anyone
        if (SpawnRules.WantsDrip(variant) && creature != null)
            creature.SetDrip();
        if (SpawnRules.WantsDead(variant) && creature != null)
            creature.ServerKillOnSpawn();
        Server.Instance.Spawn(spawned.gameObject);
        Status = $"spawned {entry.DisplayName}";
        return true;
    }

    private static bool BeginClientSpawn(in SpawnEntry entry, SpawnVariant variant, float distance,
        bool creditKill, Camera camera)
    {
        var me = GameContext.LocalPlayer;
        // captured, not re-read later: buyitem only swaps the held item on the SERVER, so until the
        // rpc round-trips the client still sees this one in hand. the pump matches on that identity
        // changing, which is the only way to tell a fresh arrival from a repeat of the same species
        var replaced = me.Holding.HeldItem;
        var cam = camera.transform;
        // the item actually arrives in the hand, not at pos: buyitem instantiates here and then
        // immediately runs setsyncedholder + sethelditem, so distance is effectively inert on this
        // path. pos still comes from the same camera rather than vector3.zero, because an unowned
        // item can survive at it when setsyncedholder refuses the holder, and under the map is
        // worse than in front of the player
        var pos = cam.position + cam.forward * distance;
        _pendingEntry = entry;
        _pendingVariant = variant;
        _pendingCreditKill = creditKill;
        _pendingReplaced = replaced;
        _pendingPlayer = me;
        _pendingDeadline = Time.unscaledTime + PendingTimeoutSeconds;
        _pendingHardDeadline = Time.unscaledTime + PendingHardTimeoutSeconds;
        _pendingOverdueReported = false;
        IsPending = true;
        // isfree short-circuits both the affordability check and the deduction; the sole legitimate
        // caller never passes it
        Server.Instance.BuyItem(entry.Id, me, replaced, pos, Quaternion.identity, isFree: true);
        Status = $"spawning {entry.DisplayName}...";
        return true;
    }

    // driven from spawnerfeature.onupdate
    public static void Tick()
    {
        if (!IsPending)
            return;
        // a pending record only ever exists on the client path, so this is the client liveness
        // check. the admission gate is deliberately NOT re-run: it refuses a boss while a boss
        // fight is active, and a client boss spawn starts that very fight
        if (!SessionLiveness(host: false, out var reason, out var me))
        {
            CancelPending(reason);
            return;
        }
        if (!ReferenceEquals(me, _pendingPlayer))
        {
            CancelPending("the local player changed while the spawn was in flight");
            return;
        }
        var held = me.Holding.HeldItem;
        // both halves are required. matching on id alone matches the ALREADY-HELD item on the very
        // first poll whenever its id equals the requested one - not a rare collision but the
        // deterministic result of spawning the same creature twice in a row, which is exactly what
        // respawn last is for; the pump would kill the creature already in hand, report success,
        // and leave the new one alive. matching on held.ID rather than held.Creature.ID is what
        // lets the 25 non-creature prefabs complete at all
        if (held != null && !ReferenceEquals(held, _pendingReplaced) && held.ID == _pendingEntry.Id)
        {
            CompletePending(held, me);
            return;
        }
        if (Time.unscaledTime >= _pendingHardDeadline)
        {
            // the watch is dropped here and the residual is accepted, not overlooked. an arrival
            // after this point stays alive even for a dead variant, and neither alternative is
            // better: watching forever deadlocks the feature, because buyitem's server body returns
            // silently on every validation failure (server.cs:1807) so a REJECTED request is
            // indistinguishable from a slow one and would never release the buttons; and keeping a
            // watch open past the record would eventually match an unrelated later pickup of the
            // same species - fished up or picked off the ground - and kill something nobody asked
            // to kill, which is strictly worse than leaving one alive. so the message warns instead
            CancelPending(SpawnRules.WantsDead(_pendingVariant)
                ? $"{_pendingEntry.DisplayName} did not arrive within {PendingHardTimeoutSeconds:0.#}s - if it lands late it will be ALIVE"
                : $"{_pendingEntry.DisplayName} did not arrive within {PendingHardTimeoutSeconds:0.#}s");
            return;
        }
        if (!_pendingOverdueReported && Time.unscaledTime >= _pendingDeadline)
        {
            // reported late, deliberately NOT cancelled: the rpc is still outstanding, and a dead
            // variant abandoned here would arrive alive with nothing watching to kill it
            _pendingOverdueReported = true;
            Status = $"{_pendingEntry.DisplayName} is taking longer than {PendingTimeoutSeconds:0.#}s - still watching";
        }
    }

    public static void CancelPending(string reason)
    {
        if (!IsPending)
            return;
        ClearPending();
        Status = reason;
    }

    private static void CompletePending(Item held, Player me)
    {
        var name = _pendingEntry.DisplayName;
        var wantsDead = SpawnRules.WantsDead(_pendingVariant);
        var creditKill = _pendingCreditKill;
        var creature = held.Creature;
        ClearPending();
        if (!wantsDead)
        {
            Status = $"spawned {name}";
            return;
        }
        if (creature == null)
        {
            // spawnrules already blocks dead on a non-creature; this is the belt-and-braces branch
            Status = $"{name} arrived, but it has no creature component to kill";
            return;
        }
        Kill(creature, me, creditKill);
        Status = creditKill ? $"spawned {name} and killed it with credit" : $"spawned {name} and killed it";
    }

    // killed on the first frame the item is observed, with no settling delay: buyitem hands
    // simulation of the held item to our own connection, so an attackingfish in hand could
    // otherwise land a predicted hit during the alive window
    private static void Kill(Creature creature, Player me, bool creditKill)
    {
        var point = creature.transform.position;
        var camera = GameContext.MainCamera;
        var dir = camera != null ? camera.transform.forward : Vector3.forward;
        if (creditKill)
        {
            // localhit calls the same server.hitcreature underneath and adds what the raw route
            // omits: the oncreaturedeath event, the first-creature achievement, killscore bonuses,
            // the setitemmultiplier write, playerskills.onkill and the hitmarker. it requires
            // player.Owner.IsLocalClient, which the local player satisfies, and rangedhit is false
            // so no headshot multiplier is applied to a shot that never happened
            creature.LocalHit(creature.transform, point, dir, me, KillDamage, rangedHit: false);
        }
        else
        {
            // NOT silent: the rpc body runs serverchangehp AND observerhit, so every OTHER player in
            // the lobby sees blood and impact effects, and the hp change still drives ondeath and
            // the journal. what this route omits is kill CREDIT, nothing else
            Server.Instance.HitCreature(creature, me, KillDamage, point, dir);
        }
    }

    private static void ClearPending()
    {
        IsPending = false;
        _pendingOverdueReported = false;
        // dropped so a completed spawn cannot pin a destroyed item or a departed player alive
        _pendingReplaced = null;
        _pendingPlayer = null;
    }
}
