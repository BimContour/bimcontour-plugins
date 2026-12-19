using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The single transaction of one build run: every element of the run is created inside it and the
///     changes reach the model in one step, so Revit shows one undo entry for the whole run and the
///     failure handling of <see cref="WallByFaceFailureSuppressor" /> works on the run as a whole.
/// </summary>
/// <remarks>
///     The transaction is opened with the failure suppressor, which deletes warnings and resolves errors
///     instead of cancelling the transaction. An unresolvable error changes the outcome of the commit:
///     <see cref="Commit" /> returns <see langword="false" />, the whole run is rolled back, and the caller
///     reports the reason in every row. Element-level failures are caught by the builders themselves and
///     do not abort the run.
/// </remarks>
internal sealed class BuildRunTransaction : IDisposable
{
    private readonly Transaction _transaction;
    private readonly Document _document;
    private readonly WallByFaceFailureSuppressor _suppressor;
    private bool _finished;

    private BuildRunTransaction(Document document, Transaction transaction, WallByFaceFailureSuppressor suppressor)
    {
        _document = document;
        _transaction = transaction;
        _suppressor = suppressor;
    }

    /// <summary>The failures Revit could not resolve; empty when the run committed.</summary>
    public IReadOnlyList<string> Messages => _suppressor.Messages;

    /// <summary>The status of the underlying transaction.</summary>
    public TransactionStatus Status => _transaction.GetStatus();

    /// <summary>Starts the single run transaction with the failure suppressor of the run.</summary>
    /// <param name="document">The document the run changes.</param>
    /// <param name="name">The transaction name shown by Revit in the undo list.</param>
    public static BuildRunTransaction Start(Document document, string name, Microsoft.Extensions.Logging.ILogger? logger = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var suppressor = new WallByFaceFailureSuppressor(logger);
        var transaction = new Transaction(document, name);

        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(suppressor);
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();

        return new BuildRunTransaction(document, transaction, suppressor);
    }

    /// <summary>
    ///     Regenerates the document inside the open transaction. The mass basis needs it: the placed
    ///     instance has no usable geometry until the document is regenerated.
    /// </summary>
    public void Regenerate()
    {
        if (_transaction.GetStatus() != TransactionStatus.Started) return;

        _document.Regenerate();
    }

    /// <summary>Commits the run; a rolled back commit keeps the model untouched.</summary>
    /// <returns><see langword="true" /> when the run reached the model.</returns>
    public bool Commit()
    {
        if (_finished) return false;

        _finished = true;
        return _transaction.Commit() == TransactionStatus.Committed;
    }

    /// <summary>Rolls an unfinished transaction back: without a commit the run leaves no trace.</summary>
    public void Dispose()
    {
        if (_finished) return;

        _finished = true;
        try
        {
            if (_transaction.GetStatus() == TransactionStatus.Started) _transaction.RollBack();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // The document may already be closed (Revit shutdown): there is nothing to roll back then.
        }
    }
}
