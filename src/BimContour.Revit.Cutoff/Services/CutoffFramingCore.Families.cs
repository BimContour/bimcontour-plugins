using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using BimContour.Revit.Cutoff.Core.Settings;
using Nice3point.Revit.Toolkit.Options;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Семейства отсечек: поиск готового типоразмера в проекте и генерация семейства «каркас несущий»
///     из шаблона Revit (профиль квадратного сечения, материал, привязка длины к торцевым плоскостям).
/// </summary>
internal static partial class CutoffFramingCore
{
    /// <summary>Ищет в проекте готовый типоразмер семейства отсечки (повторно семейство не создаётся).</summary>
    private static FamilySymbol ExistingSymbol(Document doc, string familyName, string typeName,
        BuiltInCategory category = BuiltInCategory.OST_StructuralFraming)
    {
        return new FilteredElementCollector(doc).OfCategory(category)
            .OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
            .FirstOrDefault(x => x.Family != null
                                 && string.Equals(x.Family.Name, familyName, StringComparison.Ordinal)
                                 && string.Equals(x.Name, typeName, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Возвращает типоразмер семейства отсечки: готовый из проекта либо сгенерированный из шаблона
    ///     «Метрическая система, несущий каркас - Балки и раскосы» (шаблон лежит в ProgramData Revit).
    ///     Профиль — квадрат <paramref name="section" />; у внешней отсечки он центрирован по осям Y/Z.
    /// </summary>
    private static FamilySymbol EnsureRectSymbol(Document project, double section, string familyName, string typeName,
        string materialName, Color color, int transparency, bool centered = false,
        string? templateOverride = null, BuiltInCategory category = BuiltInCategory.OST_StructuralFraming)
    {
        var existing = ExistingSymbol(project, familyName, typeName, category);
        if (existing != null) return existing;

        var version = project.Application.VersionNumber;
        var templates = new[]
        {
            @"C:\ProgramData\Autodesk\RVT " + version + @"\Family Templates\Russian\Метрическая система, несущий каркас - Балки и раскосы.rft",
            @"C:\ProgramData\Autodesk\RVT " + version + @"\Family Templates\English\Metric Structural Framing - Beams and Braces.rft"
        };
        var template = templateOverride;
        if (string.IsNullOrWhiteSpace(template)) template = templates.FirstOrDefault(File.Exists);
        if (string.IsNullOrWhiteSpace(template) || !File.Exists(template))
        {
            throw new FileNotFoundException(
                $"Не найден шаблон семейства несущего каркаса для Revit {version}. Ожидаемые пути: "
                + string.Join("; ", templates) + ". Установите шаблоны семейств Revit или создайте семейство «"
                + familyName + "» вручную.", templates[0]);
        }

        var familyPath = Path.Combine(Path.GetTempPath(), familyName + ".rfa");
        Document? familyDoc = null;
        try
        {
            try
            {
                familyDoc = project.Application.NewFamilyDocument(template);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    $"Не удалось открыть шаблон семейства несущего каркаса «{template}»: {exception.Message}", exception);
            }

            using (var transaction = new Transaction(familyDoc, "Отсечки: создать семейство отсечки"))
            {
                transaction.Start();
                var templateForms = new FilteredElementCollector(familyDoc).WhereElementIsNotElementType()
                    .Where(x => x is GenericForm).Select(x => x.Id).ToList();
                if (templateForms.Count > 0) familyDoc.Delete(templateForms);
                var manager = familyDoc.FamilyManager;
                if (manager.CurrentType == null) manager.NewType(typeName);
                else if (!string.Equals(manager.CurrentType.Name, typeName, StringComparison.Ordinal)) manager.RenameCurrentType(typeName);

                var endPlanes = new FilteredElementCollector(familyDoc).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>()
                    .Where(x => Math.Abs(x.Normal.Normalize().DotProduct(XYZ.BasisX)) > 0.99)
                    .Select(x => new { Plane = x, X = (x.BubbleEnd.X + x.FreeEnd.X) / 2.0 })
                    .OrderBy(x => x.X).ToList();
                if (endPlanes.Count < 2)
                    throw new InvalidOperationException("В шаблоне семейства не найдены торцевые опорные плоскости.");
                var left = endPlanes.First();
                var right = endPlanes.Last();
                if (right.X - left.X < 1e-6)
                    throw new InvalidOperationException("Торцевые опорные плоскости шаблона семейства совпадают.");

                var sketch = SketchPlane.Create(familyDoc, Plane.CreateByNormalAndOrigin(XYZ.BasisX, new XYZ(left.X, 0, 0)));
                Func<double, double, XYZ> point = (y, z) => new XYZ(left.X, y, z);
                var profile = new CurveArray();
                var low = centered ? -section / 2.0 : 0.0;
                var high = centered ? section / 2.0 : section;
                var coordinates = new[]
                {
                    Tuple.Create(low, low), Tuple.Create(high, low),
                    Tuple.Create(high, high), Tuple.Create(low, high)
                };
                for (var i = 0; i < coordinates.Length; i++)
                {
                    var a = coordinates[i];
                    var b = coordinates[(i + 1) % coordinates.Length];
                    profile.Append(Line.CreateBound(point(a.Item1, a.Item2), point(b.Item1, b.Item2)));
                }
                var profiles = new CurveArrArray();
                profiles.Append(profile);
                var extrusion = familyDoc.FamilyCreate.NewExtrusion(true, profiles, sketch, right.X - left.X);
                var materialId = Material.Create(familyDoc, materialName);
                if (familyDoc.GetElement(materialId) is Material material)
                {
                    material.Color = color;
                    material.Transparency = transparency;
                }
                var materialParameter = extrusion.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (materialParameter != null && !materialParameter.IsReadOnly) materialParameter.Set(materialId);
                familyDoc.Regenerate();

                var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = true };
                var endFaces = Solids(extrusion.get_Geometry(options)).SelectMany(s => s.Faces.Cast<Face>())
                    .OfType<PlanarFace>().Where(f => Math.Abs(f.FaceNormal.Normalize().DotProduct(XYZ.BasisX)) > 0.99 && f.Reference != null)
                    .Select(f => new { Face = f, X = Midpoint(f).X }).OrderBy(x => x.X).ToList();
                if (endFaces.Count < 2)
                    throw new InvalidOperationException("У созданной геометрии семейства не найдены торцевые грани.");
                var view = new FilteredElementCollector(familyDoc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().FirstOrDefault(x => !x.IsTemplate);
                if (view == null) throw new InvalidOperationException("В семействе не найден план для привязки размеров.");
                familyDoc.FamilyCreate.NewAlignment(view, left.Plane.GetReference(), endFaces.First().Face.Reference);
                familyDoc.FamilyCreate.NewAlignment(view, right.Plane.GetReference(), endFaces.Last().Face.Reference);
                transaction.Commit();
            }

            var save = new SaveAsOptions { OverwriteExistingFile = true };
            familyDoc.SaveAs(familyPath, save);
            var loaded = familyDoc.LoadFamily(project, new FamilyLoadOptions());
            if (loaded == null)
                throw new InvalidOperationException("Семейство отсечки не удалось загрузить в проект.");
            return loaded.GetFamilySymbolIds().Select(id => project.GetElement(id)).OfType<FamilySymbol>()
                       .FirstOrDefault(x => string.Equals(x.Name, typeName, StringComparison.Ordinal))
                   ?? throw new InvalidOperationException("Загруженный типоразмер отсечки не найден в проекте.");
        }
        catch (Exception exception) when (exception is not InvalidOperationException && exception is not FileNotFoundException)
        {
            throw new InvalidOperationException(
                $"Не удалось создать семейство «{familyName}» из шаблона несущего каркаса: {exception.Message}", exception);
        }
        finally
        {
            if (familyDoc != null) familyDoc.Close(false);
        }
    }

    /// <summary>Семейство внутренней отсечки: профиль 50×50 в положительном квадранте Y/Z (внутрь помещения).</summary>
    internal static FamilySymbol EnsureInternalSymbol(Document project, double section)
    {
        return EnsureRectSymbol(project, section, CutoffDefaults.InternalFamilyName, CutoffDefaults.InternalTypeName,
            CutoffDefaults.InternalMaterialName, new Color(255, 128, 64), 70);
    }

    /// <summary>Семейство внешней отсечки: центрированный профиль 30×30 (поворот не нужен).</summary>
    internal static FamilySymbol EnsureExternalSymbol(Document project, double section)
    {
        return EnsureRectSymbol(project, section, CutoffDefaults.ExternalFamilyName, CutoffDefaults.ExternalTypeName,
            CutoffDefaults.ExternalMaterialName, new Color(64, 180, 255), 75, centered: true);
    }

    /// <summary>Ближайший к отметке уровень из заранее собранного списка уровней документа.</summary>
    private static Level NearestLevel(IReadOnlyList<Level> levels, double z)
    {
        return levels.OrderBy(x => Math.Abs(x.Elevation - z)).FirstOrDefault()
               ?? throw new InvalidOperationException("В проекте нет уровней — отсечку не к чему привязать.");
    }

    /// <summary>
    ///     Создаёт экземпляр семейства отсечки по оси сегмента. Наружный угол профиля и ось остаются
    ///     на границе объёма; сечение поворачивается внутрь перебором четырёх углов
    ///     (<see cref="OrientInstances" />). Примыкания отключаются, иначе Revit тянет балку к соседям.
    /// </summary>
    private static FamilyInstance CreateNativeInstance(Document doc, FamilySymbol symbol, Segment segment,
        IReadOnlyList<Level> levels)
    {
        var a = segment.InwardA.Normalize();
        var b = segment.InwardB.Normalize();
        var path = segment.Line.Clone();
        segment.PlacementLine = path.Clone();
        // Keep a stable local handedness before testing the four rotations.
        var initialAxis = path.ComputeDerivatives(0.5, true).BasisX.Normalize();
        if (initialAxis.DotProduct(a.CrossProduct(b)) > 0) path = path.CreateReversed();
        var level = NearestLevel(levels, Math.Min(path.GetEndPoint(0).Z, path.GetEndPoint(1).Z));
        FamilyInstance instance;
        try { instance = doc.Create.NewFamilyInstance(path, symbol, level, StructuralType.Beam); }
        catch { instance = doc.Create.NewFamilyInstance(path, symbol, level, StructuralType.Brace); }
        var rotation = instance.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE);
        if (rotation == null || rotation.IsReadOnly)
            throw new InvalidOperationException("У семейства отсечки нет записываемого параметра поворота сечения.");
        rotation.Set(0.0);
        try { StructuralFramingUtils.DisallowJoinAtEnd(instance, 0); StructuralFramingUtils.DisallowJoinAtEnd(instance, 1); } catch { }
        return instance;
    }

    private static Tuple<double, double> InwardExtents(FamilyInstance instance, Segment segment)
    {
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false };
        var maxA = double.MinValue;
        var maxB = double.MinValue;
        foreach (var solid in Solids(instance.get_Geometry(options)))
            foreach (Edge edge in solid.Edges)
                foreach (var point in edge.AsCurve().Tessellate())
                {
                    var projection = SafeProject(segment.Line, point);
                    if (projection == null) continue;
                    var offset = point - projection.XYZPoint;
                    maxA = Math.Max(maxA, offset.DotProduct(segment.InwardA.Normalize()));
                    maxB = Math.Max(maxB, offset.DotProduct(segment.InwardB.Normalize()));
                }
        return Tuple.Create(maxA, maxB);
    }

}
