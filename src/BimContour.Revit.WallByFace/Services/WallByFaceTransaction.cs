using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Starts the transactions of the WallByFace engine with the failure handling that keeps a run
///     going: warnings are deleted and resolvable errors are resolved instead of cancelling the
///     transaction. The caller checks the returned <c>TransactionStatus</c> and reports the reason of a
///     rollback through <see cref="WallByFaceFailureSuppressor.Messages" />.
/// </summary>
internal static class WallByFaceTransaction
{
    /// <summary>Starts a transaction with a fresh failure suppressor.</summary>
    /// <param name="document">The document the transaction changes.</param>
    /// <param name="name">The transaction name shown by Revit in the undo list.</param>
    public static Transaction Start(Document document, string name) =>
        Start(document, name, new WallByFaceFailureSuppressor());

    /// <summary>
    ///     Starts a transaction whose failures are handled by the given suppressor; the caller reads its
    ///     <see cref="WallByFaceFailureSuppressor.Messages" /> after the commit to report a rollback.
    /// </summary>
    /// <param name="document">The document the transaction changes.</param>
    /// <param name="name">The transaction name shown by Revit in the undo list.</param>
    /// <param name="suppressor">The failure suppressor of this transaction.</param>
    public static Transaction Start(Document document, string name, WallByFaceFailureSuppressor suppressor)
    {
        var transaction = new Transaction(document, name);

        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(suppressor);
        transaction.SetFailureHandlingOptions(options);

        transaction.Start();
        return transaction;
    }
}
