namespace HowToFish.ModMenu.Spawn;

// the host/client capability matrix as one pure function, so it is unit-testable without unity and
// so no ui branch can disagree with another about what is possible. every refusal carries the
// reason the disabled button renders - nothing is ever hidden, because a user who cannot spawn
// drip should be able to see that it is a server restriction and not a missing feature
public static class SpawnRules
{
    public static bool WantsDead(SpawnVariant variant)
        => variant == SpawnVariant.Dead || variant == SpawnVariant.DripDead;

    public static bool WantsDrip(SpawnVariant variant)
        => variant == SpawnVariant.Drip || variant == SpawnVariant.DripDead;

    // the picker's slider advertises 1-10, but that range is presentation metadata only:
    // setting<t>.bind passes no acceptablevaluerange (setting.cs:83), so min/max never reach the
    // cfg and a hand-edited or reloaded file can put any float in Distance - including nan and
    // infinity, both of which bepinex's float converter parses. an unclamped value reaches
    // object.instantiate as cam.position + cam.forward * distance, which spawns a NETWORKED object
    // at a non-finite position and hands fishnet coordinates to replicate. clamped here rather than
    // at the ui so the hotkey path and any later caller get the same treatment
    public const float MinDistance = 1f;
    public const float MaxDistance = 10f;

    public static float ClampDistance(float distance)
    {
        // nan first and explicitly: every comparison against nan is false, so the two below would
        // let it straight through
        if (float.IsNaN(distance))
            return MinDistance;
        if (distance < MinDistance)
            return MinDistance;
        return distance > MaxDistance ? MaxDistance : distance;
    }

    public static string Label(SpawnVariant variant)
    {
        switch (variant)
        {
            case SpawnVariant.Dead:
                return "Spawn Dead";
            case SpawnVariant.Drip:
                return "Spawn Drip";
            case SpawnVariant.DripDead:
                return "Spawn Drip Dead";
            default:
                return "Spawn";
        }
    }

    // per-species result of the "is this boss quiet once it is dead" audit. killing a boss on spawn
    // suppresses the boss-fight lifecycle, but not work a subclass runs from its own onstartclient
    // or fixedupdate: a dead albatross still flies, still screams every few seconds and still
    // throws a projectile at every alive player. until a species has been audited it counts as
    // loud, which disables its dead variants on the host as well as the client.
    // deliberately a switch and not a static collection: src/spawn holds no mutable static state
    public static bool IsQuietWhenDead(string key)
    {
        switch (key)
        {
            // no boss has passed the audit yet, and albatross has been checked and fails. an
            // audited-quiet species becomes a case label here plus a row in spawnrulestests
            default:
                return false;
        }
    }

    // order matters. the creature check is first so a non-creature reports why it cannot be killed
    // rather than reporting a drip restriction; the drip check precedes the boss checks so a client
    // asking for drip dead is told about drip, which is the nearer and more permanent obstacle
    public static bool Allows(in SpawnEntry entry, SpawnVariant variant, bool isHost, out string reason)
    {
        var dead = WantsDead(variant);
        var drip = WantsDrip(variant);

        if ((dead || drip) && !entry.IsCreature)
        {
            reason = "only creatures can be killed or given drip";
            return false;
        }
        if (drip && !isHost)
        {
            // _isdrip is a serveronly-write syncvar, so fishnet rejects the write beneath the
            // game's own code on a client and the local value does not even change: patching
            // setdrip's own guard out would buy nothing
            reason = "drip is server-only - host the lobby to spawn drip";
            return false;
        }
        if (dead && entry.IsBoss && !isHost)
        {
            // a client has to spawn alive first, and creature.onstartclient starts the lobby-wide
            // boss fight the moment it arrives, before anything could kill it
            reason = "a client must spawn a boss alive, which starts the fight for the whole lobby";
            return false;
        }
        if (dead && entry.IsBoss && !entry.QuietWhenDead)
        {
            reason = "this boss has not been audited for what it does while dead";
            return false;
        }
        reason = null;
        return true;
    }

    // an advisory that does not block. only 39 of the 60 creatures have a drip mesh; for the other
    // 21 setdrip still sets a real synced flag that the journal and item.hover read, there is just
    // no visual. this is the case most likely to be "tidied" into a rejection later - do not
    public static string Note(in SpawnEntry entry, SpawnVariant variant)
        => WantsDrip(variant) && entry.IsCreature && !entry.HasDrip
            ? "no drip variant - the flag is set and synced, but the model does not change"
            : null;
}
