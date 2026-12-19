using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     The row selection of the groups table and the «Показать в 3D» action over the selected rows.
/// </summary>
public sealed partial class GroupsTabViewModel
{
    /// <summary>
    ///     Remembers the rows selected in the table; the «Показать в 3D» and «Объединить группы»
    ///     actions run only while rows are selected. Call on the UI thread.
    /// </summary>
    public void SetSelectedRows(IReadOnlyList<SectionGroupRowViewModel> rows)
    {
        _selectedRows = rows;
        HasSelection = rows.Count > 0;
    }

    /// <summary>
    ///     Drops the remembered selection. Called when the table contents are replaced: the old rows
    ///     no longer exist, and an action over them must not run.
    /// </summary>
    private void ClearSelection()
    {
        _selectedRows = Array.Empty<SectionGroupRowViewModel>();
        HasSelection = false;
    }

    /// <summary>
    ///     Selects the chosen groups' elements in Revit and shows them in the active view, so the
    ///     user can verify a group before assigning a mass or merging it with its neighbors.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowIn3D))]
    private void ShowIn3D()
    {
        if (_selectedRows.Count == 0 || _uiApplication is null) return;

        var uiApplication = _uiApplication;
        var rows = _selectedRows.ToList();
        _revit.Post(() => SelectGroups(uiApplication, rows));
    }

    private void SelectGroups(UIApplication uiApplication, IReadOnlyList<SectionGroupRowViewModel> rows)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Откройте документ, чтобы выделить элементы.", StatusMessageType.Error));
                return;
            }

            // Ids are document-local: selecting groups of another document would pick same-numbered
            // elements that have nothing to do with the run.
            if (!IsSourceDocument(uiDocument.Document))
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    "Группы относятся к другому документу — переключитесь на него или сгруппируйте заново.",
                    StatusMessageType.Error));
                return;
            }

            var ids = rows
                .SelectMany(row => row.Group.ElementIds)
                .Distinct()
                .Select(id => id.ToElementId())
                .Where(id => id.ToElement(uiDocument.Document) is not null)
                .ToList();

            if (ids.Count == 0)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus("Элементы групп не найдены в открытом документе.", StatusMessageType.Error));
                return;
            }

            if (ids.Count > MaxSelectInRevitCount)
            {
                _dispatcher.InvokeIfNeeded(() => SetStatus(
                    $"Выделение в Revit ограничено {MaxSelectInRevitCount} элементами, отмечено {ids.Count}. " +
                    "Выберите меньше групп.",
                    StatusMessageType.Error));
                return;
            }

            // The UI selection API has no Nice3point wrapper; the element lookup and id conversion
            // live in the plugin modules, which reference the fluent extensions.
            uiDocument.Selection.SetElementIds(ids);
            uiDocument.ShowElements(ids);

            _dispatcher.InvokeIfNeeded(() => SetStatus($"Выделено {ids.Count} элементов в Revit.", StatusMessageType.Info));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to select the group elements in Revit.");
            _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось выделить элементы: {exception.Message}", StatusMessageType.Error));
        }
    }

    private bool CanShowIn3D() => HasSelection;
}
