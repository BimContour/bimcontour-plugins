using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.Tep.Views;

/// <summary>
///     Represents the ТЭП plugin window: a modeless Fluent window with the «Позиции», «Расчёт»,
///     «Результаты», «Источники» and «Настройки» tabs, the shared instruction button and the persisted
///     window geometry and table column widths.
/// </summary>
public sealed partial class TepView
{
    /// <summary>Creates the window and restores its persisted geometry.</summary>
    public TepView()
    {
        InitializeComponent();

        // Theme, modeless hide-on-close and geometry persistence come from the PluginWindow base.

        // Match the ribbon button: the plugin icon and its localized name.
        Title = TepPlugin.DisplayName;

        RestoreGeometry(LoadSettings);
        WindowStatePersistence.AttachPerTab(this, MainTabs, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(CatalogView.CatalogTable, TepCatalogView.ColumnWidthsPrefix, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(PositionsView.PositionsTable, TepConstants.PositionsColumnPrefix, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsView.CountsTable, TepConstants.ResultsColumnPrefix, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(ResultsView.MessagesTable, TepConstants.ResultMessagesColumnPrefix, LoadSettings, SaveSettings);
        ColumnWidthsPersistence.Track(SourcesView.SourcesTable, TepConstants.SourcesColumnPrefix, LoadSettings, SaveSettings);
    }

    /// <inheritdoc />
    protected override UiSettings LoadSettings()
        => Host.GetService<JsonSettingsStore<AppSettings>>().Load();

    /// <inheritdoc />
    protected override void SaveSettings(UiSettings settings)
        => Host.GetService<JsonSettingsStore<AppSettings>>().Save((AppSettings)settings);
}
