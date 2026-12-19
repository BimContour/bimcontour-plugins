using Microsoft.Extensions.Logging;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The single transaction of one «Контур стен» build: every created wall reaches the model in one
///     step, so Revit shows one undo entry for the whole run and the failure handling of
///     <see cref="WallContourFailureSuppressor" /> works on the run as a whole.
/// </summary>
/// <remarks>
///     The transaction is opened with the failure suppressor, which deletes warnings and resolves errors
///     instead of cancelling the transaction. An unresolvable error changes the outcome of the commit:
///     <see cref="Commit" /> returns <see langword="false" />, the whole run is rolled back, and the
///     caller reports the reason in every row. A wall that Revit refuses to create is caught by the
///     builder itself and does not abort the run.
/// </remarks>
internal sealed class ContourBuildTransaction : IDisposable
{
    private readonly Transaction _transaction;
    private readonly WallContourFailureSuppressor _suppressor;
    private bool _finished;

    private ContourBuildTransaction(Transaction transaction, WallContourFailureSuppressor suppressor)
    {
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
    /// <param name="logger">The plugin log for the unresolved failure details.</param>
    public static ContourBuildTransaction Start(Document document, string name, ILogger? logger = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var suppressor = new WallContourFailureSuppressor(logger);
        var transaction = new Transaction(document, name);

        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(suppressor);
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();

        return new ContourBuildTransaction(transaction, suppressor);
    }

    /// <summary>Commits the run; a rolled back commit keeps the model untouched.</summary>
    /// <returns><see langword="true" /> when the run reached the model.</returns>
    public bool Commit()
    {
        if (_finished) return false;

        // The flag is raised only after the commit returned: a throwing commit leaves the transaction
        // to Dispose, which rolls an unfinished transaction back.
        var committed = _transaction.Commit() == TransactionStatus.Committed;
        _finished = true;
        return committed;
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
