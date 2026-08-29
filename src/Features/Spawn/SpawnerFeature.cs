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
    private const float LabelWidth = 140f;

    private static readonly SpawnVariant[] Variants =
    {
        SpawnVariant.Alive, SpawnVariant.Dead, SpawnVariant.Drip, SpawnVariant.DripDead,
    };

    public override string Name => "Spawner";
    public override Tab Tab => Tab.Spawn;
    public override string Description => "spawn any item or fish from the game's own prefab registry";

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
        // this text is not visible at the moment of disable either - menurenderer collapses a
        // disabled feature's body without calling onmenu - it is what the status line reads when
        // the feature is next switched back on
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

        DrawSearch();
        DrawList();
        DrawVariantButtons();
        DrawStatus(hosting);
    }

    private void DrawSearch()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Search", GUILayout.Width(LabelWidth));
        var next = GUILayout.TextField(_search);
        GUILayout.EndHorizontal();
        if (next == _search)
            return;
        _search = next;
        // the selection can scroll out from under an armed boss confirm as the list narrows
        _isArmed = false;
    }

    private void DrawList()
    {
        SpawnSearch.Filter(SpawnCatalog.Entries, _filter.Value, _search, _visible);
        if (_visible.Count == 0)
        {
            // an empty catalog means gameinfo.awake has not filled the registry yet; spawncatalog
            // retries the build on every access, so this resolves itself once a level is loaded
            GUILayout.Label(SpawnCatalog.Entries.Count == 0 ? "catalog not loaded yet" : "no matches",
                MenuStyle.DimLabel);
            return;
        }
        // nests inside the tab's own scroll view, which is legal imgui; wheel routing between the
        // two is the known irritation and is on the smoke checklist
        _listScroll = GUILayout.BeginScrollView(_listScroll, GUILayout.Height(ListHeight));
        foreach (var entry in _visible)
        {
            var selected = _hasSelection && _selected.Id == entry.Id;
            var tag = entry.IsBoss ? "boss" : entry.IsCreature ? "fish" : "item";
            // menustyle.pickerrow, NOT gui.skin.button: the base button style assigns its on-state
            // background from its normal one, so a toggle drawn with it shows no selection at all.
            // pickerrow is the same style with a real on-state, which is what smoke row a5 checks
            var next = GUILayout.Toggle(selected, $"{entry.DisplayName}   ({tag})", MenuStyle.PickerRow);
            if (next == selected)
                continue;
            _isArmed = false;  // a new selection never inherits an armed boss confirm
            _hasSelection = next;
            if (next)
                _selected = entry;
        }
        GUILayout.EndScrollView();
    }

    private void DrawVariantButtons()
    {
        if (!_hasSelection)
        {
            GUILayout.Label("pick something from the list", MenuStyle.DimLabel);
            return;
        }
        // the picker re-filters under the selection, so a narrowed search can leave the selected row
        // invisible while its buttons stay live - name the target so a spawn is never a surprise
        GUILayout.Label($"selected: {_selected.DisplayName}", MenuStyle.DimLabel);
        if (_isArmed && Time.unscaledTime >= _armedUntil)
            _isArmed = false;

        // evaluated once per imgui event rather than once per button: canact does several game
        // lookups, and the reason strings are needed twice below
        for (var i = 0; i < Variants.Length; i++)
            _allowed[i] = SpawnService.CanAct(_selected, Variants[i], out _reasons[i]);

        var pending = SpawnService.IsPending;
        GUILayout.BeginHorizontal();
        for (var i = 0; i < Variants.Length; i++)
        {
            var variant = Variants[i];
            var armed = _isArmed && _armedVariant == variant;
            var label = armed
                ? $"confirm: {SpawnRules.Label(variant)} {_selected.DisplayName}?"
                : SpawnRules.Label(variant);
            GUI.enabled = _allowed[i] && !pending;
            if (GUILayout.Button(new GUIContent(label, _allowed[i] ? SpawnRules.Note(_selected, variant) : _reasons[i])))
                Activate(variant, armed);
            GUI.enabled = true;
        }
        GUILayout.EndHorizontal();

        // printed as well as tooltipped: a tooltip on a disabled control is not something to rely
        // on, and nothing about why a button is off should require hovering it
        for (var i = 0; i < Variants.Length; i++)
        {
            var line = _allowed[i] ? SpawnRules.Note(_selected, Variants[i]) : _reasons[i];
            if (!string.IsNullOrEmpty(line))
                GUILayout.Label($"{SpawnRules.Label(Variants[i])} - {line}", MenuStyle.DimLabel);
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

    private static void DrawStatus(bool hosting)
    {
        // the mode is always stated, so host versus client is never a guess
        GUILayout.Label(hosting
            ? "host - spawns land in front of the camera; all four variants are open"
            : "client - the item arrives in your hands; dead is a kill once it lands; drip is host-only",
            MenuStyle.DimLabel);
        var status = SpawnService.Status;
        if (!string.IsNullOrEmpty(status))
            GUILayout.Label(status, MenuStyle.DimLabel);
    }
}
