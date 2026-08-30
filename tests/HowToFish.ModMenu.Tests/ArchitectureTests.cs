using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HowToFish.ModMenu.Core;
using HowToFish.ModMenu.Core.Settings;
using Xunit;

namespace HowToFish.ModMenu.Tests;

// reflection over type metadata is the replacement for a separate pure-math project. its honest
// limit: metadata cannot see which members a method body calls, so it cannot prove a quarantined
// namespace never calls quaternion.euler - that rule is enforced by execution (a native member
// throws the moment a test touches it). mono.cecil il scanning is the escalation if that proves
// insufficient
public class ArchitectureTests
{
    // namespaces that must stay engine-neutral: no game type, no unity runtime type, no mutable
    // static state. adding one here is the whole registration step - the facts below read the set
    private static readonly string[] QuarantinedNamespaces =
    {
        "HowToFish.ModMenu.Aim",
        "HowToFish.ModMenu.Spawn",
        "HowToFish.ModMenu.UI.Logic",
    };

    private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static Assembly Plugin => typeof(Feature).Assembly;

    private static IEnumerable<Type> PluginTypes()
    {
        try
        {
            return Plugin.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t != null);
        }
    }

    private static IEnumerable<Type> TypesIn(string space)
        => PluginTypes().Where(t => t.Namespace == space);

    private static IEnumerable<Type> QuarantinedTypes()
        => QuarantinedNamespaces.SelectMany(TypesIn);

    [Fact]
    public void PluginAssemblyLoadsCompletely()
    {
        // without this every test below silently narrows to whatever happened to load, so a
        // missing managed dll would look like a passing boundary rather than a broken resolver
        Assert.Null(Record.Exception(() => Plugin.GetTypes()));
    }

    [Fact]
    public void QuarantinedNamespacesNameNoGameType()
    {
        var offenders = new List<string>();
        foreach (var type in QuarantinedTypes())
        {
            foreach (var field in type.GetFields(AllMembers))
                Check(offenders, type, field.Name, field.FieldType);
            foreach (var property in type.GetProperties(AllMembers))
                Check(offenders, type, property.Name, property.PropertyType);
            foreach (var method in type.GetMethods(AllMembers))
            {
                Check(offenders, type, method.Name, method.ReturnType);
                foreach (var parameter in method.GetParameters())
                    Check(offenders, type, $"{method.Name}({parameter.Name})", parameter.ParameterType);
            }
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void QuarantinedNamespacesHoldNoMutableStaticState()
    {
        var offenders = (from type in QuarantinedTypes()
                         from field in type.GetFields(BindingFlags.Static | BindingFlags.Public
                             | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                         where !field.IsLiteral
                         // a static readonly value type or string cannot be mutated through the
                         // field, so it is order-safe; a static readonly reference type is not
                         where !(field.IsInitOnly && (field.FieldType.IsValueType || field.FieldType == typeof(string)))
                         select $"{type.Name}.{field.Name}").ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryQuarantinedNamespaceResolvesToAtLeastOneType()
    {
        // a typo in the list above would silently reduce both facts to a no-op: they would iterate
        // an empty sequence and pass. this is the only thing standing between that and a green build
        Assert.NotEmpty(QuarantinedNamespaces);
        foreach (var space in QuarantinedNamespaces)
            Assert.True(TypesIn(space).Any(), $"quarantined namespace '{space}' matched no type");
    }

    [Fact]
    public void EveryFeatureConstructs()
    {
        // the framework rejects reserved and duplicate setting keys at construction, so this is
        // the pre-flight for exactly that: featuremanager would otherwise fault the feature at
        // startup with only a log line to show for it
        foreach (var type in PluginTypes().Where(t => !t.IsAbstract && typeof(Feature).IsAssignableFrom(t)))
        {
            var exception = Record.Exception(() => Activator.CreateInstance(type));
            Assert.True(exception == null, $"{type.Name} failed to construct: {exception}");
        }
    }

    [Fact]
    public void EveryHarmonyPatchClassIsOwnedByAFeatureOrADeclaredSharedHolder()
    {
        // featuremanager discovers patch classes only inside a feature or inside a declared shared
        // holder, so an orphan compiles, deploys and then silently never patches anything - a
        // failure with no log line and no greyed-out row to notice it by
        var holders = new HashSet<Type>(FeatureManager.SharedPatchHolders);
        var orphans = new List<string>();
        var seen = 0;
        foreach (var type in PluginTypes())
        {
            // matched by full name so this test needs no compile-time harmony reference of its own
            var isPatch = false;
            foreach (var attribute in type.GetCustomAttributes(false))
                if (attribute.GetType().FullName == "HarmonyLib.HarmonyPatch")
                    isPatch = true;
            if (!isPatch)
                continue;
            seen++;
            var owner = type.DeclaringType;
            if (owner != null && (typeof(Feature).IsAssignableFrom(owner) || holders.Contains(owner)))
                continue;
            orphans.Add(type.FullName);
        }
        // without this the test passes vacuously if the enumeration ever stops seeing attributes
        Assert.True(seen > 0, "no [HarmonyPatch] classes were found at all - the enumeration is broken");
        Assert.Empty(orphans);
    }

    private static void Check(ICollection<string> offenders, Type owner, string member, Type type)
    {
        foreach (var part in Flatten(type))
        {
            var assembly = part.Assembly.GetName().Name;
            if (assembly != null && assembly.StartsWith("Assembly-CSharp", StringComparison.Ordinal))
                offenders.Add($"{owner.Name}.{member} -> {part.FullName}");
        }
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type == null)
            yield break;
        if (type.IsByRef || type.IsArray || type.IsPointer)
        {
            foreach (var inner in Flatten(type.GetElementType()))
                yield return inner;
            yield break;
        }
        yield return type;
        if (!type.IsGenericType)
            yield break;
        foreach (var argument in type.GetGenericArguments())
        foreach (var inner in Flatten(argument))
            yield return inner;
    }

    // test-local features: featuremanager only scans its own assembly, so these are never
    // discovered by the plugin at runtime
    private sealed class SectionOrderingFeature : Feature
    {
        public override string Name => "Section Ordering Fixture";
        public override Tab Tab => Tab.Misc;

        public SectionOrderingFeature()
        {
            Toggle("Front", true);
            Section("Advanced");
            Slider("Behind", 1f, 0f, 2f);
        }

        internal IReadOnlyList<SettingKind> Kinds
        {
            get
            {
                var kinds = new List<SettingKind>();
                foreach (var setting in DeclaredSettings)
                    kinds.Add(setting.Kind);
                return kinds;
            }
        }
    }

    private sealed class SectionKeyCollisionFeature : Feature
    {
        public override string Name => "Section Collision Fixture";
        public override Tab Tab => Tab.Misc;

        public SectionKeyCollisionFeature()
        {
            Toggle("Advanced", false);
            Section("Advanced");
        }
    }

    private sealed class ReservedSectionKeyFeature : Feature
    {
        public override string Name => "Reserved Section Fixture";
        public override Tab Tab => Tab.Misc;

        public ReservedSectionKeyFeature() => Section("Enabled");
    }

    private sealed class ReservedExpandedKeyFeature : Feature
    {
        public override string Name => "Reserved Expanded Fixture";
        public override Tab Tab => Tab.Misc;

        public ReservedExpandedKeyFeature() => Toggle("Expanded", false);
    }

    [Fact]
    public void ExpandedIsAFrameworkReservedSettingKey()
    {
        // expanded is bound by featuremanager on the same path as enabled and hotkey, so a feature
        // declaring it would bind the same cfg key twice and the renderer would fight the feature
        // over the card's expansion state
        Assert.Throws<InvalidOperationException>(() => new ReservedExpandedKeyFeature());
    }

    [Fact]
    public void ASectionMarkerIsAnOrdinaryDeclaredSettingInDeclarationOrder()
    {
        var feature = new SectionOrderingFeature();
        Assert.Equal(new[] { SettingKind.Toggle, SettingKind.Section, SettingKind.Slider }, feature.Kinds);
        var marker = feature.DeclaredSettings[1];
        Assert.Equal("Advanced", marker.Key);
        Assert.Equal(typeof(bool), marker.ValueType);
    }

    [Fact]
    public void ASectionKeyGoesThroughTheSameCollisionChecksAsAnySetting()
    {
        Assert.Throws<InvalidOperationException>(() => new SectionKeyCollisionFeature());
        Assert.Throws<InvalidOperationException>(() => new ReservedSectionKeyFeature());
    }
}
