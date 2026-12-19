using Autodesk.Revit.DB;
using BimContour.Revit.ModelComparer.Core.Comparison;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.Services;

/// <summary>
///     Reads the geometry fingerprint of one element for the comparison: the bounds of its solids and
///     their total volume. The fingerprint is independent of parameters — it describes the shape the
///     element actually has in the model, not the values that produced it. Runs on the Revit thread
///     and reads only: no transaction is opened and the model is never written.
///     The read is best-effort: an element whose geometry is absent or cannot be read yields
///     <see langword="null" /> (reported as «нет данных»), an element with an empty geometric
///     representation yields <see cref="ElementGeometry.None" />; one broken element never fails the
///     whole run.
/// </summary>
public sealed class ModelGeometryReader
{
    /// <summary>
    ///     The geometry options of the comparison: references and hidden objects are irrelevant to the
    ///     fingerprint, so they are not computed.
    /// </summary>
    private static readonly Options GeometryOptions = new()
    {
        ComputeReferences = false,
        IncludeNonVisibleObjects = false,
        DetailLevel = ViewDetailLevel.Medium
    };

    private readonly ILogger<ModelGeometryReader> _logger;

    /// <summary>Creates the geometry reader.</summary>
    /// <param name="logger">The logger of unreadable geometry.</param>
    public ModelGeometryReader(ILogger<ModelGeometryReader> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Reads the geometry fingerprint of one element. The solids of the element and of its family
    ///     symbol are reduced to one bounding box and one volume; curves and mesh vertices extend the
    ///     box, so a line-like element is compared at least by its extent.
    /// </summary>
    /// <param name="element">The element to read; the caller guarantees the Revit thread.</param>
    /// <returns>
    ///     The fingerprint; <see cref="ElementGeometry.None" /> when the geometric representation is
    ///     empty; <see langword="null" /> when the geometry is absent or could not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="element" /> is <see langword="null" />.</exception>
    public ElementGeometry? Read(Element element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));

        try
        {
            var geometry = element.get_Geometry(GeometryOptions);
            if (geometry is null) return null;

            var accumulator = new GeometryAccumulator();
            Collect(geometry, Transform.Identity, accumulator);
            return accumulator.ToElementGeometry();
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "ModelComparer: геометрия элемента {ElementId} не прочитана — элемент не участвует в проверке геометрии.",
                ReadElementId(element));

            return null;
        }
    }

    /// <summary>
    ///     Walks one geometry object. A family instance is read through its symbol geometry, which the
    ///     instance transforms into place: the symbol geometry is parsed by Revit per instance, so
    ///     instance-driven shapes (a beam length, a door width) are read as they actually are.
    /// </summary>
    private void Collect(GeometryObject geometry, Transform transform, GeometryAccumulator accumulator)
    {
        switch (geometry)
        {
            case Solid solid:
                accumulator.AddSolid(solid, transform);
                break;
            case Curve curve:
                accumulator.AddCurve(curve, transform);
                break;
            case Mesh mesh:
                accumulator.AddMesh(mesh, transform);
                break;
            case Point point:
                accumulator.AddPoint(transform.OfPoint(point.Coord));
                break;
            case GeometryInstance instance:
                CollectInstance(instance, transform, accumulator);
                break;
            case GeometryElement element:
                foreach (var child in element) Collect(child, transform, accumulator);
                break;
        }
    }

    /// <summary>
    ///     Reads the symbol geometry of one instance. A symbol whose geometry cannot be parsed loses
    ///     the instance's contribution instead of failing the whole element.
    /// </summary>
    private void CollectInstance(GeometryInstance instance, Transform transform, GeometryAccumulator accumulator)
    {
        try
        {
            var symbolGeometry = instance.GetSymbolGeometry();
            if (symbolGeometry is null) return;

            Collect(symbolGeometry, transform.Multiply(instance.Transform), accumulator);
        }
        catch (Exception exception)
        {
            // The fingerprint would be partial: the element is reported as «нет данных» instead.
            accumulator.MarkIncomplete();
            _logger.LogDebug(exception, "ModelComparer: геометрия символа семейства не прочитана — экземпляр пропущен.");
        }
    }

    /// <summary>The element id for the log; a broken id reads as zero.</summary>
    private static long ReadElementId(Element element)
    {
        try
        {
            return element.Id.ToLong();
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>
    ///     Collects the bounds and the volume of the geometry objects of one element. The work happens
    ///     in the Revit internal units (feet); the fingerprint converts to millimetres and cubic metres
    ///     once, when the element is finished.
    /// </summary>
    private sealed class GeometryAccumulator
    {
        private bool _hasGeometry;
        private bool _isIncomplete;
        private double _minX = double.PositiveInfinity;
        private double _minY = double.PositiveInfinity;
        private double _minZ = double.PositiveInfinity;
        private double _maxX = double.NegativeInfinity;
        private double _maxY = double.NegativeInfinity;
        private double _maxZ = double.NegativeInfinity;
        private double _volume;

        /// <summary>Remembers that a part of the geometry could not be parsed, so the fingerprint is partial.</summary>
        public void MarkIncomplete() => _isIncomplete = true;

        /// <summary>Adds one solid: its bounds and its volume.</summary>
        public void AddSolid(Solid solid, Transform transform)
        {
            var faces = solid.Faces;
            if (faces is null || faces.Size == 0) return;

            // A solid without usable bounds cannot be compared: it would leave the box infinite.
            var bounds = solid.GetBoundingBox();
            if (bounds is null) return;

            AddBox(bounds, transform);

            // The volume is signed by the face orientation; the fingerprint needs its magnitude.
            var volume = Math.Abs(solid.Volume);
            if (volume > 0) _volume += volume;
        }

        /// <summary>Adds the extent of one curve: the bounding box of the shape of a line-like element.</summary>
        public void AddCurve(Curve curve, Transform transform)
        {
            var points = curve.Tessellate();
            if (points is null || points.Count == 0) return;

            foreach (var point in points) AddPoint(transform.OfPoint(point));
        }

        /// <summary>Adds the extent of a mesh: an imported or surface geometry has no solids to compare.</summary>
        public void AddMesh(Mesh mesh, Transform transform)
        {
            var vertices = mesh.Vertices;
            if (vertices is null || vertices.Count == 0) return;

            foreach (var vertex in vertices) AddPoint(transform.OfPoint(vertex));
        }

        /// <summary>Adds one point to the bounds.</summary>
        public void AddPoint(XYZ point)
        {
            if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsNaN(point.Z)) return;

            _minX = Math.Min(_minX, point.X);
            _minY = Math.Min(_minY, point.Y);
            _minZ = Math.Min(_minZ, point.Z);
            _maxX = Math.Max(_maxX, point.X);
            _maxY = Math.Max(_maxY, point.Y);
            _maxZ = Math.Max(_maxZ, point.Z);
            _hasGeometry = true;
        }

        /// <summary>Adds the eight corners of a bounding box, transformed into the model space.</summary>
        private void AddBox(BoundingBoxXYZ box, Transform transform)
        {
            var min = box.Min;
            var max = box.Max;
            var composed = box.Transform is null ? transform : transform.Multiply(box.Transform);

            AddPoint(composed.OfPoint(new XYZ(min.X, min.Y, min.Z)));
            AddPoint(composed.OfPoint(new XYZ(max.X, min.Y, min.Z)));
            AddPoint(composed.OfPoint(new XYZ(min.X, max.Y, min.Z)));
            AddPoint(composed.OfPoint(new XYZ(max.X, max.Y, min.Z)));
            AddPoint(composed.OfPoint(new XYZ(min.X, min.Y, max.Z)));
            AddPoint(composed.OfPoint(new XYZ(max.X, min.Y, max.Z)));
            AddPoint(composed.OfPoint(new XYZ(min.X, max.Y, max.Z)));
            AddPoint(composed.OfPoint(new XYZ(max.X, max.Y, max.Z)));
        }

        /// <summary>The fingerprint in millimetres and cubic metres; <see langword="null" /> when a part of the geometry failed.</summary>
        public ElementGeometry? ToElementGeometry()
        {
            if (_isIncomplete) return null;
            if (!_hasGeometry) return ElementGeometry.None;

            var bounds = new GeometryBounds(
                ToMillimeters(_minX),
                ToMillimeters(_minY),
                ToMillimeters(_minZ),
                ToMillimeters(_maxX),
                ToMillimeters(_maxY),
                ToMillimeters(_maxZ));

            var volume = UnitUtils.ConvertFromInternalUnits(_volume, UnitTypeId.CubicMeters);

            return new ElementGeometry(bounds, volume);
        }

        private static double ToMillimeters(double feet) =>
            UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);
    }
}
