using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Реестр методов расчёта: находит метод по позиции и идентификатору метода.
/// </summary>
public sealed class TepMethodRegistry
{
    private readonly Dictionary<string, List<ITepPositionMethod>> _byPosition;

    /// <summary>
    ///     Создаёт реестр из набора методов.
    /// </summary>
    public TepMethodRegistry(IEnumerable<ITepPositionMethod> methods)
    {
        _byPosition = new Dictionary<string, List<ITepPositionMethod>>(StringComparer.Ordinal);
        foreach (ITepPositionMethod method in methods)
        {
            if (!_byPosition.TryGetValue(method.PositionId, out List<ITepPositionMethod>? list))
            {
                list = new List<ITepPositionMethod>();
                _byPosition[method.PositionId] = list;
            }

            list.Add(method);
        }
    }

    /// <summary>
    ///     Создаёт реестр со всеми методами MVP.
    /// </summary>
    public static TepMethodRegistry CreateDefault() => new(Methods.MvpMethods.CreateAll());

    /// <summary>
    ///     Находит метод по позиции и идентификатору метода или <see langword="null" />.
    /// </summary>
    public ITepPositionMethod? Find(string positionId, string methodId)
    {
        if (!_byPosition.TryGetValue(positionId, out List<ITepPositionMethod>? methods)) return null;
        return methods.Find(m => string.Equals(m.Id, methodId, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Все методы позиции в порядке регистрации.
    /// </summary>
    public IReadOnlyList<ITepPositionMethod> GetMethods(string positionId) =>
        _byPosition.TryGetValue(positionId, out List<ITepPositionMethod>? methods)
            ? methods
            : new List<ITepPositionMethod>();
}
