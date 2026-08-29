namespace HowToFish.ModMenu.Spawn;

// one row of the picker: built once from the game's prefab registry and then treated as plain
// data. nothing here is a game handle, which is what keeps the capability matrix testable outside
// unity - and what lets the matrix be a pure function instead of scattered ifs in the ui
public readonly struct SpawnEntry
{
    public readonly byte Id;
    public readonly string DisplayName;
    // displayname with spaces stripped and lowercased, the same key shape gameinfo builds for its
    // own lookup, so a query typed the way the dev console expects it still matches
    public readonly string Key;
    public readonly bool IsCreature;
    public readonly bool IsBoss;
    public readonly bool HasDrip;
    // whether this boss subclass is known to stay quiet after being killed on spawn. false for
    // every species until it has been audited, which is what gates the host's dead variants
    public readonly bool QuietWhenDead;

    public SpawnEntry(byte id, string displayName, string key, bool isCreature, bool isBoss,
        bool hasDrip, bool quietWhenDead)
    {
        Id = id;
        DisplayName = displayName;
        Key = key;
        IsCreature = isCreature;
        IsBoss = isBoss;
        HasDrip = hasDrip;
        QuietWhenDead = quietWhenDead;
    }
}
