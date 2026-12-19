namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Строка таблицы «Сообщения последней операции» вкладки «Результаты»: одно сообщение сервиса
///     построения/удаления проверочных элементов (создание типа, перевод старых элементов,
///     предупреждение о высоте этажа, ошибка и т. п.).
/// </summary>
public sealed class TepOperationMessageRowViewModel
{
    /// <summary>Создаёт строку сообщения.</summary>
    /// <param name="text">Текст сообщения.</param>
    public TepOperationMessageRowViewModel(string text)
    {
        Text = text;
    }

    /// <summary>Текст сообщения.</summary>
    public string Text { get; }
}
