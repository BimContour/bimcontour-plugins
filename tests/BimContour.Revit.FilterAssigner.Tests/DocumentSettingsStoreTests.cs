using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.ElementFilter;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Revit API tests for <see cref="DocumentSettingsStore" />: the configuration round-trips through
///     Extensible Storage, a second save overwrites the single payload instead of creating another
///     data storage, and clearing removes it.
/// </summary>
public sealed class DocumentSettingsStoreTests : RevitApiTest
{
    private readonly DocumentSettingsStore _store = new(new ConfigurationSerializer());

    private Document _document = null!;

    [Before(Test)]
    public void SeedDocument()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Load_OnCleanDocument_ReturnsNull()
    {
        await Assert.That(_store.Load(_document)).IsNull();
    }

    [Test]
    public async Task Save_ThenLoad_RoundTripsTheConfiguration()
    {
        Save(Configuration("Stored", AssignmentScope.ActiveView, "Alpha"));

        var loaded = _store.Load(_document);

        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.Name).IsEqualTo("Stored");
        await Assert.That(loaded.Scope).IsEqualTo(AssignmentScope.ActiveView);
        await Assert.That(loaded.Filter.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls" });
        await Assert.That(loaded.ExcludedCategories).IsEquivalentTo(new[] { "OST_Floors" });
        await Assert.That(loaded.Rules.Count).IsEqualTo(1);
        await Assert.That(loaded.Rules[0].TargetParameterName).IsEqualTo("Марка");
        await Assert.That(loaded.Rules[0].ConstantValue).IsEqualTo("Alpha");
        await Assert.That(loaded.Rules[0].TargetKind).IsEqualTo(TargetKind.Type);
    }

    [Test]
    public async Task Save_Twice_KeepsASingleDataStorage()
    {
        Save(Configuration("First", AssignmentScope.AllInProject, "Old"));
        Save(Configuration("Second", AssignmentScope.AllInProject, "New"));

        var loaded = _store.Load(_document);
        await Assert.That(loaded!.Name).IsEqualTo("Second");
        await Assert.That(loaded.Rules[0].ConstantValue).IsEqualTo("New");

        var storageCount = _document.CollectElements().OfClass<DataStorage>().ToElements().Count;
        await Assert.That(storageCount).IsEqualTo(1);
    }

    [Test]
    public async Task Clear_RemovesTheStoredConfiguration()
    {
        Save(Configuration("Stored", AssignmentScope.AllInProject, "Alpha"));

        using (var transaction = new Transaction(_document, "Clear settings"))
        {
            transaction.Start();
            _store.Clear(_document);
            transaction.Commit();
        }

        await Assert.That(_store.Load(_document)).IsNull();
    }

    [Test]
    public async Task Clear_OnCleanDocument_DoesNotThrow()
    {
        using (var transaction = new Transaction(_document, "Clear settings"))
        {
            transaction.Start();
            _store.Clear(_document);
            transaction.Commit();
        }

        await Assert.That(_store.Load(_document)).IsNull();
    }

    private void Save(AssignmentConfiguration configuration)
    {
        using var transaction = new Transaction(_document, "Save settings");
        transaction.Start();
        var saved = _store.Save(_document, configuration);
        transaction.Commit();
        if (!saved) throw new InvalidOperationException("The configuration was not stored.");
    }

    private static AssignmentConfiguration Configuration(string name, AssignmentScope scope, string value)
    {
        return new AssignmentConfiguration(
            name,
            scope,
            new ElementFilterDefinition(
                new[] { "OST_Walls" },
                new[] { new ParameterEqualityRule("Марка", "А*", ParameterRuleOperator.Contains) }),
            new[] { "OST_Floors" },
            new[] { new AssignmentRule("Марка", value, TargetKind.Type) });
    }
}
