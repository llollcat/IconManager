namespace IconManager.Core.Models;

/// <summary>Цвет новых иконок по умолчанию.</summary>
public enum DefaultColorMode
{
    /// <summary>Фирменный цвет иконки из каталога (для иконок без своего цвета — синий).</summary>
    Brand = 0,

    /// <summary>Выбранный пользователем фиксированный цвет из палитры.</summary>
    Selected = 1,

    /// <summary>Случайный цвет из палитры при каждом подборе.</summary>
    Random = 2,
}
