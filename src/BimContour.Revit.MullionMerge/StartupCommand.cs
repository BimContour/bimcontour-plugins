using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.MullionMerge;

[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public sealed class StartupCommand : HotCommand
{
    protected override void RunOwn(UIApplication application)
    {
        Host.GetService<MullionMergeManager>().Run(application);
    }
}
