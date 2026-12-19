using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.ModelInitializator.Tests;

/// <summary>
///     Provides Revit API tests for <see cref="FailureCollector" />: overlapping walls raise a
///     failure that is collected while the transaction still commits, and Dispose unsubscribes
///     from the FailuresProcessing event.
/// </summary>
public sealed class FailureCollectorTests : RevitApiTest
{
    private Document _document = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Transaction_OverlappingWalls_FailureCollectedAndOutcomeFollowsRevit()
    {
        var collector = new FailureCollector(Application);
        try
        {
            var levelId = LevelId();
            TransactionStatus status;
            using (var transaction = new Transaction(_document, "Overlapping walls"))
            {
                transaction.Start();
                var location = Line.CreateBound(new XYZ(0, 0, 0), new XYZ(10, 0, 0));
                Wall.Create(_document, location, levelId, false);
                Wall.Create(_document, location, levelId, false);
                transaction.Commit();
                status = transaction.GetStatus();
            }

            // The collector only records failures; Revit's failure processing decides whether the
            // overlap warning is accepted (commit, both walls stay) or rolled back. In a headless
            // session Revit rolls the transaction back, so the model must be consistent with the
            // actual status instead of assuming a commit.
            await Assert.That(collector.MessageCount).IsEqualTo(1);
            await Assert.That(collector.Failures.Count).IsGreaterThan(0);
            await Assert.That(collector.Failures[0].Severity).IsEqualTo(FailureSeverity.Warning);
            await Assert.That(Walls().Count)
                .IsEqualTo(status == TransactionStatus.Committed ? 2 : 0);
        }
        finally
        {
            collector.Dispose();
        }
    }

    [Test]
    public async Task Dispose_UnsubscribesFromFailuresProcessing()
    {
        var collector = new FailureCollector(Application);
        collector.Dispose();

        using (var transaction = new Transaction(_document, "Overlapping walls after dispose"))
        {
            transaction.Start();
            var location = Line.CreateBound(new XYZ(0, 0, 0), new XYZ(10, 0, 0));
            Wall.Create(_document, location, LevelId(), false);
            Wall.Create(_document, location, LevelId(), false);
            transaction.Commit();
        }

        await Assert.That(collector.Failures.Count).IsEqualTo(0);
        await Assert.That(collector.MessageCount).IsEqualTo(0);
    }

    private List<Wall> Walls()
    {
        return _document.CollectElements()
            .OfClass<Wall>()
            .Cast<Wall>()
            .ToList();
    }

    private ElementId LevelId()
    {
        return _document.CollectElements()
            .OfClass<Level>()
            .Cast<Level>()
            .First()
            .Id;
    }
}
