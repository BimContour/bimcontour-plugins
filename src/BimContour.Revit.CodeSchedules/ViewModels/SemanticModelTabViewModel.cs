using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     One position in the semantic-model table: the row values and the readable rule text shown in
///     the details panel.
/// </summary>
public sealed class SemanticModelPositionRowViewModel
{
    public SemanticModelPositionRowViewModel(ReportPosition position)
    {
        Position = position ?? throw new ArgumentNullException(nameof(position));

        Code = position.Code;
        Article = position.Article;
        Group = position.Group;
        Sheet = position.Sheet;
        EnabledText = position.Enabled ? "да" : "нет";
        Unit = position.Unit;
        MethodText = ClassificationMethods.DisplayText(position.Classification.Method);
        ConditionText = ClassificationRuleText.Format(position.Classification);
        RequiredText = ClassificationRuleText.FormatNames(position.Parameters.Required);
        CalculationText = ClassificationRuleText.FormatNames(position.Parameters.Calculation);
        ColumnsText = ClassificationRuleText.FormatNames(position.Parameters.EffectiveColumns);
        ValuesText = ClassificationRuleText.FormatNames(position.Classification.Values);
        CategoriesText = ClassificationRuleText.FormatNames(position.Classification.Categories);
        PathText = string.Join(" / ", position.Path);
        Formula = position.Formula;
        Note = position.Classification.Note ?? string.Empty;
        ToolTip = ConditionText;
    }

    /// <summary>The domain position.</summary>
    public ReportPosition Position { get; }

    public string Code { get; }

    public string Article { get; }

    public string Group { get; }

    public string Sheet { get; }

    public string EnabledText { get; }

    public string Unit { get; }

    public string MethodText { get; }

    /// <summary>The readable condition tree, or the flat property list.</summary>
    public string ConditionText { get; }

    public string RequiredText { get; }

    public string CalculationText { get; }

    public string ColumnsText { get; }

    public string ValuesText { get; }

    public string CategoriesText { get; }

    public string PathText { get; }

    public string Formula { get; }

    public string Note { get; }

    public string ToolTip { get; }

    /// <summary>Whether the position is enabled in the report.</summary>
    public bool Enabled => Position.Enabled;
}

/// <summary>
///     The «Модель» tab of the «Новые спецификации» page: loads the report semantic model from a
///     JSON file, keeps the path in the settings and shows every position with its classification
///     rule in a readable form.
/// </summary>
public sealed partial class SemanticModelTabViewModel : NewSpecificationsTabViewModel
{
    private readonly SemanticModelService _service;
    private readonly ILogger<SemanticModelTabViewModel> _logger;

    [ObservableProperty] private string _modelPath = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasModel;
    [ObservableProperty] private SemanticModelPositionRowViewModel? _selectedPosition;
    [ObservableProperty] private string _reportName = string.Empty;
    [ObservableProperty] private string _positionsSummary = string.Empty;
    [ObservableProperty] private string _parametersSummary = string.Empty;
    [ObservableProperty] private string _generatedAtText = string.Empty;

    public SemanticModelTabViewModel(
        SemanticModelService service,
        ILogger<SemanticModelTabViewModel> logger)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _service.ModelChanged += OnModelChanged;
    }

    /// <summary>The page title in the tab strip.</summary>
    public override string Title => "Модель";

    public override System.Windows.Media.ImageSource? Icon { get; } = PageIcons.Load("TabMain16.png");

    public bool IsModelMissing => !HasModel;

    /// <summary>The model positions in export order.</summary>
    public BulkObservableCollection<SemanticModelPositionRowViewModel> Rows { get; } = new();

    /// <summary>The non-blocking model warnings.</summary>
    public ObservableCollection<string> Warnings { get; } = new();

    /// <summary>The report-level notes.</summary>
    public ObservableCollection<string> Notes { get; } = new();

    public bool HasWarnings => Warnings.Count > 0;

    public bool HasNotes => Notes.Count > 0;

    /// <summary>Auto-loads the model remembered in the settings.</summary>
    public void Initialize()
    {
        try
        {
            var model = _service.LoadFromSettings();
            if (model is null)
            {
                SetStatus("Семантическая модель не загружена — выберите файл модели.", StatusMessageType.Info);
                return;
            }

            ModelPath = _service.ModelPath;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось загрузить сохранённую семантическую модель.");
            SetStatus("Не удалось загрузить модель: " + exception.Message, StatusMessageType.Error);
        }
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите семантическую модель отчёта",
            Filter = "Семантическая модель отчёта (*.json)|*.json|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };

        if (!string.IsNullOrWhiteSpace(ModelPath) && File.Exists(ModelPath))
            dialog.FileName = ModelPath;

        if (dialog.ShowDialog() != true) return;

        ModelPath = dialog.FileName;
        LoadModel();
    }

    [RelayCommand(CanExecute = nameof(CanLoadModel))]
    private void LoadModel()
    {
        if (string.IsNullOrWhiteSpace(ModelPath)) return;

        IsBusy = true;
        try
        {
            var model = _service.Load(ModelPath);
            SetStatus(
                $"Модель «{model.ReportName}» загружена: позиций {model.Positions.Count}, включено {model.EnabledPositions.Count}.",
                model.Warnings.Count > 0 ? StatusMessageType.Error : StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "CodeSchedules: не удалось прочитать семантическую модель «{Path}».", ModelPath);
            SetStatus("Не удалось прочитать модель: " + exception.Message, StatusMessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanLoadModel() => !IsBusy && !string.IsNullOrWhiteSpace(ModelPath);

    partial void OnModelPathChanged(string value) => LoadModelCommand.NotifyCanExecuteChanged();

    partial void OnIsBusyChanged(bool value) => LoadModelCommand.NotifyCanExecuteChanged();

    partial void OnHasModelChanged(bool value) => OnPropertyChanged(nameof(IsModelMissing));

    private void OnModelChanged(object? sender, EventArgs args) => ApplyModel();

    private void ApplyModel()
    {
        var model = _service.Model;
        if (model is null) return;

        ModelPath = _service.ModelPath;
        ReportName = model.ReportName;
        PositionsSummary = $"Позиций: {model.Positions.Count} · включено: {model.EnabledPositions.Count}";
        ParametersSummary =
            $"Параметров: {model.ParameterNames.Count} · параметров классификации: {model.ClassificationParameterNames.Count}";
        GeneratedAtText = model.GeneratedAt is { } generatedAt
            ? "Выгружена: " + generatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
            : string.Empty;
        HasModel = true;

        Rows.ReplaceAll(model.Positions.Select(position => new SemanticModelPositionRowViewModel(position)));

        Warnings.Clear();
        foreach (var warning in model.Warnings) Warnings.Add(warning);

        Notes.Clear();
        foreach (var note in model.Notes) Notes.Add(note);

        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(IsModelMissing));

        SelectedPosition = Rows.FirstOrDefault();
        SetStatus(
            model.Warnings.Count == 0
                ? "Модель загружена."
                : $"Модель загружена; предупреждений: {model.Warnings.Count}.",
            model.Warnings.Count == 0 ? StatusMessageType.Info : StatusMessageType.Error);
    }
}
