using System.Collections.Generic;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Services;
using HowToFish.ModMenu.Core.Settings;
using HowToFish.ModMenu.Spawn;
using HowToFish.ModMenu.UI;
using UnityEngine;

namespace HowToFish.ModMenu.Features.Spawn;

// the picker. owns no harmony patch, so it names no game type: spawnservice and spawncatalog hold
// every game lookup, and spawnrules holds every capability decision
public sealed class SpawnerFeature : Feature<SpawnerFeature>
{
    private const float ListHeight = 160f;
    private const float ConfirmSeconds = 3f;

    private static readonly SpawnVariant[] Variants =
    {
        SpawnVariant.Alive, SpawnVariant.Dead, SpawnVariant.Drip, SpawnVariant.DripDead,
    };

    public override string Name => "Spawner";
    public override Tab Tab => Tab.Spawn;
    public override string Description => "spawn any item or fish from the game's own prefab registry";
    public override MenuIcon Icon => MenuIcon.Fish;

    private readonly Setting<SpawnFilter> _filter;
    private readonly Setting<float> _distance;
    private readonly Setting<bool> _creditKill;
    private readonly Setting<Bind> _respawnLast;

    // transient ui state. the search query is deliberately NOT a setting: it is not something a
    // restart should restore
    private readonly List<SpawnEntry> _visible = new List<SpawnEntry>();
    private readonly bool[] _allowed = new bool[Variants.Length];
    private readonly string[] _reasons = new string[Variants.Length];
    private string _search = string.Empty;
    private Vector2 _listScroll;
    private SpawnEntry _selected;
    private bool _hasSelection;
    private SpawnVariant _armedVariant;
    private bool _isArmed;
    private float _armedUntil;
    private SpawnEntry _lastEntry;
    private SpawnVariant _lastVariant;
    private bool _hasLast;

    public SpawnerFeature()
    {
        _filter = Choice("Filter", SpawnFilter.All, "narrow the picker to plain items or to creatures");
        _distance = Slider("Distance", 2f, SpawnRules.MinDistance, SpawnRules.MaxDistance,
            "how far in front of the camera a hosted spawn lands; inert on a client, where the item arrives in your hands");
        _creditKill = Toggle("Credit Kill", false,
            "client only: route a dead spawn through the game's own hit path so it counts for killscore, skills and achievements; inert while hosting");
        _respawnLast = HotkeySetting("Respawn Last", Bind.None,
            "repeat the last spawn; ignored while the menu is open so typing in the search box cannot fire it");
    }

    public override void OnUpdate()
    {
        SpawnService.Tick();
        // keypoll reads keyboard.current directly, which disabling the game's action maps does not
        // touch, so a letter bound here would also spawn while it is being typed into the search box
        if (MenuRenderer.IsOpen || HotkeyCapture.SuppressThisFrame)
            return;
        if (!_hasLast || !KeyPoll.WasPressed(_respawnLast.Value))
            return;
        // requestrepeat, not request: the boss confirm cannot be armed with the menu closed, so a
        // boss repeat is refused there rather than fired unconfirmed. canact's "a boss fight is
        // already active" clause is NOT a substitute - bossmanager.boss is cleared again on boss
        // death and on removal (bossmanager.cs:192,225), so one keypress after a fight ends would
        // otherwise start a fresh lobby-wide one
        SpawnService.RequestRepeat(_lastEntry, _lastVariant, _distance.Value, _creditKill.Value);
    }

    public override void OnDisabled()
    {
        // the pump only runs from onupdate, and featuremanager.tick calls onupdate for enabled
        // features only, so a record left pending here would never be polled again. cancelling is
        // the least-bad option rather than a good one: an rpc already in flight still lands, and a
        // dead variant lands alive. leaving it pending would strand it AND block every later
        // request, so it is worse on both counts
        // conditional wording on purpose: buyitem can also be rejected server-side and never land
        // at all (server.cs:1807), so "will land alive" would be a claim the client cannot make.
        // an expanded card keeps rendering onmenu while the feature is off, so this text can be on
        // screen the moment the switch flips - and if the card is collapsed it is what the status
        // line reads once it is expanded again
        SpawnService.CancelPending(
            "spawner disabled - an in-flight spawn is no longer tracked; if a dead variant lands it stays alive");
        _isArmed = false;
    }

    public override void OnMenu(Widgets w)
    {
        var hosting = SpawnService.IsHost;
        w.Choice(_filter);
        // the two role-dependent settings grey out rather than disappear, so a client can see that
        // distance exists and read why it does nothing
        GUI.enabled = hosting;
        w.Slider(_distance);
        GUI.enabled = !hosting;
        w.Toggle(_creditKill);
        GUI.enabled = true;
        w.HotkeyRow("Respawn Last", _respawnLast);

        // the card renders whenever it is EXPANDED, which is independent of the switch - so the
        // action surface has to gate on isenabled itself. spawnservice.tick only runs from
        // onupdate, i.e. only while enabled, so a request issued with the feature off would strand
        // ispending and block every later one
        var saved = GUI.enabled;
        GUI.enabled = saved && IsEnabled;
        DrawSearch(w);
        DrawList(w);
        DrawVariantButtons(w);
        GUI.enabled = saved;
        if (!IsEnabled)
            w.Dim("switch the spawner on to use the picker");
        DrawStatus(w, hosting);
    }

    private void DrawSearch(Widgets w)
    {
        // the same gui.textfield underneath, so the action-map escalation and the return/'.'
        // suppression that this box originally forced are unaffected
        var next = w.TextField("spawner.search", _search, "search the catalog");
        if (next == _search)
            return;
        _search = next;
        // the selection can scroll out from under an armed boss confirm as the list narrows
        _isArmed = false;
    }

    private void DrawList(Widgets w)
    {
        SpawnSearch.Filter(SpawnCatalog.Entries, _filter.Value, _search, _visible);
        if (_visible.Count == 0)
        {
            // an empty catalog means gameinfo.awake has not filled the registry yet; spawncatalog
            // retries the build on every access, so this resolves itself once a level is loaded
            w.Dim(SpawnCatalog.Entries.Count == 0 ? "catalog not loaded yet" : "no matches");
            return;
        }
        // nests inside the tab's own scroll view, which is legal imgui; wheel routing between the
        // two is the known irritation and is unchanged by this rework
        _listScroll = w.BeginList(_listScroll, ListHeight * Metrics.Scale);
        try
        {
            foreach (var entry in _visible)
            {
                var selected = _hasSelection && _selected.Id == entry.Id;
                var tag = entry.IsBoss ? "boss" : entry.IsCreature ? "fish" : "item";
                // selectablerow has a real selected state, so the pickerrow workaround for
                // styleinteractive's identical normal/on backgrounds is gone with the style
                if (!w.SelectableRow(entry.DisplayName, selected, tag))
                    continue;
                _isArmed = false;  // a new selection never inherits an armed boss confirm
                _hasSelection = true;
                _selected = entry;
            }
        }
        finally
        {
            w.EndList();
        }
    }

    private void DrawVariantButtons(Widgets w)
    {
        if (!_hasSelection)
        {
            w.Dim("pick something from the list");
            return;
        }
        // the picker re-filters under the selection, so a narrowed search can leave the selected
        // row invisible while its buttons stay live - name the target so a spawn is never a surprise
        w.Dim($"selected: {_selected.DisplayName}");
        if (_isArmed && Time.unscaledTime >= _armedUntil)
            _isArmed = false;

        // evaluated once per imgui event rather than once per button: canact does several game
        // lookups, and the reason strings are needed twice below
        for (var i = 0; i < Variants.Length; i++)
            _allowed[i] = SpawnService.CanAct(_selected, Variants[i], out _reasons[i]);

        var pending = SpawnService.IsPending;
        GUILayout.BeginHorizontal();
        try
        {
            for (var i = 0; i < Variants.Length; i++)
            {
                var variant = Variants[i];
                var armed = _isArmed && _armedVariant == variant;
                var label = armed
                    ? $"confirm: {SpawnRules.Label(variant)} {_selected.DisplayName}?"
                    : SpawnRules.Label(variant);
                // an armed boss confirm is a danger button, so the second click looks like what it
                // is; everything else is a normal one
                var kind = armed ? ButtonKind.Danger : ButtonKind.Normal;
                var reason = _allowed[i] ? SpawnRules.Note(_selected, variant) : _reasons[i];
                if (w.Button(label, kind, _allowed[i] && !pending, reason))
                    Activate(variant, armed);
            }
        }
        finally
        {
            GUILayout.EndHorizontal();
        }

        // printed as well as tooltipped: a tooltip on a disabled control is not something to rely
        // on, and nothing about why a button is off should require hovering it
        for (var i = 0; i < Variants.Length; i++)
        {
            var line = _allowed[i] ? SpawnRules.Note(_selected, Variants[i]) : _reasons[i];
            if (!string.IsNullOrEmpty(line))
                w.Dim($"{SpawnRules.Label(Variants[i])} - {line}");
        }
    }

    private void Activate(SpawnVariant variant, bool armed)
    {
        // a boss reaches every player in the lobby either way - alive it starts the fight for
        // everyone, dead it is still a lobby-wide event - so it takes two clicks
        if (_selected.IsBoss && !armed)
        {
            _isArmed = true;
            _armedVariant = variant;
            _armedUntil = Time.unscaledTime + ConfirmSeconds;
            return;
        }
        _isArmed = false;
        if (!SpawnService.Request(_selected, variant, _distance.Value, _creditKill.Value))
            return;
        // only an ACCEPTED request is repeatable, so the hotkey can never re-fire a refusal, and a
        // boss reaching here has already been confirmed once
        _lastEntry = _selected;
        _lastVariant = variant;
        _hasLast = true;
    }

    private static void DrawStatus(Widgets w, bool hosting)
    {
        // the mode is always stated, so host versus client is never a guess
        w.Dim(hosting
            ? "host - spawns land in front of the camera; all four variants are open"
            : "client - the item arrives in your hands; dead is a kill once it lands; drip is host-only");
        var status = SpawnService.Status;
        if (!string.IsNullOrEmpty(status))
            w.Dim(status);
    }
}
