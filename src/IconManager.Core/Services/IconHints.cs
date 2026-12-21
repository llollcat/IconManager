using IconManager.Core.Models;

namespace IconManager.Core.Services;

/// <summary>Бренд-подсказка: slug в Simple Icons и запасная встроенная иконка, если бренда нет в индексе.</summary>
public sealed record BrandAlias(string Slug, string? FallbackSlug = null);

/// <summary>Сигнал по расширению файла: основная иконка и запасная встроенная.</summary>
public sealed record ExtensionHint(
    string Source,
    string Slug,
    string? FallbackSource = null,
    string? FallbackSlug = null);

/// <summary>
/// Словарь синонимов RU/EN → иконка и подсказки по брендам/расширениям.
/// Все ключи нормализуются через <see cref="NameNormalizer"/> (транслитерация + нижний регистр).
/// </summary>
public static class IconHints
{
    private static readonly Dictionary<string, string> CategoryMap = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, BrandAlias> BrandMap = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, BrandAlias> BrandCompactMap = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ExtensionHint> ExtensionsMap = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Синонимы категорий: нормализованная фраза → slug встроенной иконки (источник "lu").</summary>
    public static IReadOnlyDictionary<string, string> CategorySynonyms => CategoryMap;

    /// <summary>Алиасы брендов: нормализованная фраза → <see cref="BrandAlias"/>.</summary>
    public static IReadOnlyDictionary<string, BrandAlias> BrandAliases => BrandMap;

    /// <summary>Подсказки по расширениям файлов (ключ — расширение с точкой в нижнем регистре).</summary>
    public static IReadOnlyDictionary<string, ExtensionHint> ExtensionHints => ExtensionsMap;

    static IconHints()
    {
        BuildCategories();
        BuildBrands();
        BuildExtensions();
    }

    private static void C(string phrase, string bundledSlug)
    {
        var key = NameNormalizer.Normalize(phrase);
        if (key.Length > 0)
        {
            CategoryMap[key] = bundledSlug;
        }
    }

    private static void B(string phrase, string slug, string? fallbackSlug = null)
    {
        var normalized = NameNormalizer.Normalize(phrase);
        if (normalized.Length == 0)
        {
            return;
        }

        var alias = new BrandAlias(slug, fallbackSlug);
        BrandMap[normalized] = alias;

        var compact = normalized.Replace(" ", string.Empty, StringComparison.Ordinal);
        BrandCompactMap.TryAdd(compact, alias);
    }

    private static void Ext(string extension, string source, string slug, string? fallbackSource = null, string? fallbackSlug = null)
    {
        ExtensionsMap[extension.ToLowerInvariant()] = new ExtensionHint(source, slug, fallbackSource, fallbackSlug);
    }

    /// <summary>Ищет синоним категории по нормализованной фразе (с запасным поиском без пробелов).</summary>
    public static bool TryGetCategory(string normalizedPhrase, out string bundledSlug)
    {
        if (CategoryMap.TryGetValue(normalizedPhrase, out var slug))
        {
            bundledSlug = slug;
            return true;
        }

        var compact = normalizedPhrase.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (CategoryMap.TryGetValue(compact, out slug))
        {
            bundledSlug = slug;
            return true;
        }

        bundledSlug = string.Empty;
        return false;
    }

    /// <summary>Ищет бренд-подсказку по нормализованной фразе (с запасным поиском без пробелов).</summary>
    public static bool TryGetBrand(string normalizedPhrase, out BrandAlias alias)
    {
        if (BrandMap.TryGetValue(normalizedPhrase, out alias!))
        {
            return true;
        }

        var compact = normalizedPhrase.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (BrandCompactMap.TryGetValue(compact, out alias!))
        {
            return true;
        }

        alias = null!;
        return false;
    }

    /// <summary>Ищет бренд-подсказку по произвольному тексту (например, строке поиска). Возвращает slug Simple Icons.</summary>
    public static bool TryResolveBrandSlug(string? text, out string slug)
    {
        var normalized = NameNormalizer.Normalize(text);
        if (normalized.Length > 0 && TryGetBrand(normalized, out var alias))
        {
            slug = alias.Slug;
            return true;
        }

        slug = string.Empty;
        return false;
    }

    private static void BuildCategories()
    {
        // Папки и документы
        C("папка", "folder"); C("папки", "folder"); C("folder", "folder"); C("folders", "folder");
        C("каталог", "folder"); C("директория", "folder"); C("directory", "folder");
        C("документы", "files"); C("мои документы", "files"); C("файлы", "files"); C("файл", "files");
        C("documents", "files"); C("my documents", "files"); C("files", "files"); C("docs", "files"); C("бумаги", "files");
        C("документ", "file-text"); C("document", "file-text"); C("договоры", "file-text"); C("договор", "file-text");
        C("pdf", "file-text"); C("тексты", "file-text"); C("texts", "file-text");
        C("таблицы", "file-spreadsheet"); C("таблица", "file-spreadsheet"); C("spreadsheets", "file-spreadsheet");
        C("excel", "file-spreadsheet"); C("эксель", "file-spreadsheet"); C("сметы", "file-spreadsheet"); C("смета", "file-spreadsheet");
        C("архив", "archive"); C("архивы", "archive"); C("archive", "archive"); C("archives", "archive"); C("zip", "archive");
        C("загрузки", "download"); C("downloads", "download"); C("download", "download"); C("скачанное", "download");
        C("торренты", "download"); C("torrents", "download");
        C("обмен", "upload"); C("upload", "upload"); C("uploaded", "upload");

        // Медиа и развлечения
        C("музыка", "music"); C("music", "music"); C("песни", "music"); C("songs", "music"); C("аудио", "music"); C("audio", "music");
        C("наушники", "headphones"); C("подкасты", "headphones"); C("podcasts", "headphones"); C("headphones", "headphones");
        C("микрофон", "mic"); C("голос", "mic"); C("диктофон", "mic"); C("recordings", "mic"); C("microphone", "mic");
        C("фото", "image"); C("фотографии", "image"); C("фотки", "image"); C("изображения", "image"); C("картинки", "image");
        C("photos", "image"); C("photo", "image"); C("images", "image"); C("pictures", "image"); C("pics", "image");
        C("обои", "image"); C("wallpapers", "image");
        C("камера", "camera"); C("camera", "camera"); C("фотоаппарат", "camera");
        C("видео", "video"); C("video", "video"); C("videos", "video"); C("ролики", "video");
        C("кино", "film"); C("фильмы", "film"); C("movies", "film"); C("films", "film"); C("сериалы", "film");
        C("медиа", "tv"); C("media", "tv"); C("телевизор", "tv");
        C("игры", "gamepad-2"); C("games", "gamepad-2"); C("game", "gamepad-2"); C("геймпад", "gamepad-2"); C("gamepad", "gamepad-2");
        C("видеомонтаж", "clapperboard"); C("монтаж", "clapperboard"); C("video editing", "clapperboard");

        // Работа, учёба, личное
        C("работа", "briefcase"); C("work", "briefcase"); C("бизнес", "briefcase"); C("business", "briefcase");
        C("офис", "briefcase"); C("office", "briefcase");
        C("учёба", "graduation-cap"); C("учеба", "graduation-cap"); C("study", "graduation-cap"); C("education", "graduation-cap");
        C("школа", "graduation-cap"); C("school", "graduation-cap"); C("университет", "graduation-cap"); C("вуз", "graduation-cap");
        C("образование", "graduation-cap");
        C("книги", "book"); C("books", "book"); C("библиотека", "book"); C("library", "book");
        C("чтение", "book-open"); C("reading", "book-open"); C("конспекты", "book-open"); C("лекции", "book-open"); C("lectures", "book-open");
        C("заметки", "notebook-pen"); C("notes", "notebook-pen"); C("записи", "notebook-pen");
        C("дом", "home"); C("home", "home"); C("house", "home"); C("домашняя", "home"); C("домашнее", "home");
        C("семья", "home"); C("family", "home");
        C("дети", "baby"); C("ребёнок", "baby"); C("ребенок", "baby"); C("детская", "baby"); C("kids", "baby"); C("baby", "baby");
        C("животные", "paw-print"); C("питомцы", "paw-print"); C("собака", "paw-print"); C("кошка", "paw-print");
        C("pets", "paw-print"); C("animals", "paw-print");
        C("природа", "leaf"); C("сад", "leaf"); C("растения", "leaf"); C("nature", "leaf"); C("garden", "leaf"); C("дача", "leaf");
        C("здоровье", "stethoscope"); C("медицина", "stethoscope"); C("врач", "stethoscope"); C("health", "stethoscope");
        C("medical", "stethoscope"); C("анализы", "stethoscope");
        C("лекарства", "pill"); C("аптека", "pill"); C("medicine", "pill"); C("pills", "pill");
        C("наука", "microscope"); C("исследования", "microscope"); C("лаборатория", "microscope"); C("science", "microscope"); C("research", "microscope");
        C("химия", "flask-conical"); C("эксперименты", "flask-conical"); C("chemistry", "flask-conical");
        C("расчёты", "calculator"); C("расчеты", "calculator"); C("калькулятор", "calculator"); C("calculator", "calculator"); C("calculations", "calculator");

        // Технологии
        C("настройки", "settings"); C("settings", "settings"); C("конфиг", "settings"); C("config", "settings");
        C("конфигурация", "settings"); C("система", "settings"); C("system", "settings");
        C("инструменты", "wrench"); C("tools", "wrench"); C("tool", "wrench"); C("утилиты", "wrench"); C("utilities", "wrench");
        C("ремонт", "hammer"); C("стройка", "hammer"); C("repair", "hammer"); C("мастерская", "hammer"); C("workshop", "hammer");
        C("код", "code-xml"); C("code", "code-xml"); C("разработка", "code-xml"); C("программирование", "code-xml");
        C("dev", "code-xml"); C("development", "code-xml"); C("исходники", "code-xml"); C("source", "code-xml"); C("src", "code-xml");
        C("терминал", "terminal"); C("terminal", "terminal"); C("консоль", "terminal"); C("console", "terminal"); C("shell", "terminal");
        C("база данных", "database"); C("базы данных", "database"); C("database", "database"); C("databases", "database");
        C("бд", "database"); C("sql", "database");
        C("сервер", "server"); C("серверы", "server"); C("server", "server"); C("servers", "server"); C("хостинг", "server"); C("hosting", "server");
        C("облако", "cloud"); C("cloud", "cloud"); C("облачные", "cloud");
        C("почта", "mail"); C("mail", "mail"); C("email", "mail"); C("письма", "mail"); C("emails", "mail");
        C("входящие", "inbox"); C("inbox", "inbox");
        C("чат", "message-circle"); C("чаты", "message-circle"); C("сообщения", "message-circle"); C("мессенджер", "message-circle");
        C("chat", "message-circle"); C("messages", "message-circle");
        C("телефон", "phone"); C("звонки", "phone"); C("phone", "phone");
        C("люди", "users"); C("сотрудники", "users"); C("персонал", "users"); C("команда", "users"); C("клиенты", "users");
        C("people", "users"); C("users", "users"); C("team", "users"); C("staff", "users"); C("hr", "users");
        C("личное", "user"); C("профиль", "user"); C("personal", "user"); C("profile", "user"); C("пользователь", "user");
        C("календарь", "calendar"); C("calendar", "calendar"); C("планы", "calendar"); C("события", "calendar"); C("events", "calendar");
        C("время", "clock"); C("расписание", "clock"); C("clock", "clock"); C("time", "clock");
        C("карты", "map"); C("map", "map"); C("maps", "map"); C("навигация", "map");
        C("места", "map-pin"); C("адреса", "map-pin"); C("places", "map-pin"); C("адрес", "map-pin");
        C("интернет", "globe"); C("сайты", "globe"); C("сайт", "globe"); C("web", "globe"); C("internet", "globe"); C("websites", "globe");

        // Быт и финансы
        C("путешествия", "plane"); C("поездки", "plane"); C("отпуск", "plane"); C("самолёт", "plane"); C("самолет", "plane");
        C("travel", "plane"); C("trips", "plane"); C("vacation", "plane");
        C("авто", "car"); C("машина", "car"); C("автомобиль", "car"); C("car", "car"); C("cars", "car");
        C("покупки", "shopping-cart"); C("заказы", "shopping-cart"); C("корзина", "shopping-cart"); C("shopping", "shopping-cart"); C("orders", "shopping-cart");
        C("магазин", "shopping-bag"); C("shop", "shopping-bag"); C("store", "shopping-bag");
        C("финансы", "wallet"); C("деньги", "wallet"); C("кошелёк", "wallet"); C("кошелек", "wallet"); C("бухгалтерия", "wallet");
        C("finance", "wallet"); C("money", "wallet"); C("accounting", "wallet");
        C("платежи", "credit-card"); C("банк", "credit-card"); C("банковские карты", "credit-card"); C("payments", "credit-card"); C("bank", "credit-card");
        C("чеки", "receipt"); C("счета", "receipt"); C("счёт", "receipt"); C("счет", "receipt"); C("расходы", "receipt");
        C("receipts", "receipt"); C("invoices", "receipt"); C("накладные", "receipt");
        C("подарки", "gift"); C("подарок", "gift"); C("gifts", "gift");
        C("еда", "utensils"); C("кухня", "utensils"); C("рецепты", "utensils"); C("food", "utensils"); C("recipes", "utensils"); C("обед", "utensils");
        C("кофе", "coffee"); C("кафе", "coffee"); C("coffee", "coffee"); C("cafe", "coffee");
        C("спорт", "dumbbell"); C("фитнес", "dumbbell"); C("тренировки", "dumbbell"); C("sport", "dumbbell"); C("fitness", "dumbbell"); C("gym", "dumbbell");
        C("творчество", "palette"); C("дизайн", "palette"); C("арт", "palette"); C("design", "palette"); C("art", "palette");
        C("рисование", "brush"); C("живопись", "brush"); C("drawing", "brush"); C("painting", "brush");
        C("черновики", "pencil"); C("черновик", "pencil"); C("drafts", "pencil");
        C("посылки", "package"); C("доставка", "package"); C("пакеты", "package"); C("packages", "package"); C("delivery", "package");
        C("коробки", "box"); C("склад", "box"); C("хранение", "box"); C("boxes", "box"); C("storage", "box"); C("warehouse", "box");

        // Разное
        C("закладки", "bookmark"); C("bookmarks", "bookmark"); C("избранное", "bookmark");
        C("теги", "tags"); C("tags", "tags"); C("метки", "tags");
        C("флаги", "flag"); C("flags", "flag");
        C("важное", "star"); C("important", "star");
        C("уведомления", "bell"); C("оповещения", "bell"); C("notifications", "bell");
        C("поиск", "search"); C("search", "search");
        C("идеи", "lightbulb"); C("идея", "lightbulb"); C("ideas", "lightbulb");
        C("стартап", "rocket"); C("стартапы", "rocket"); C("запуск", "rocket"); C("startup", "rocket"); C("startups", "rocket");
        C("любимое", "heart"); C("сердце", "heart"); C("favorites", "heart"); C("favourites", "heart");
        C("защищённое", "lock"); C("защищенное", "lock"); C("приватное", "lock"); C("пароли", "lock");
        C("passwords", "lock"); C("private", "lock"); C("secure", "lock"); C("секретное", "lock");
        C("ключи", "key"); C("ключ", "key"); C("доступы", "key"); C("лицензии", "key"); C("keys", "key"); C("licenses", "key");
        C("безопасность", "shield"); C("антивирус", "shield"); C("security", "shield");
        C("печать", "printer"); C("принтер", "printer"); C("print", "printer"); C("printer", "printer");
        C("компьютер", "monitor"); C("пк", "monitor"); C("computer", "monitor"); C("pc", "monitor"); C("монитор", "monitor");
        C("ноутбук", "laptop"); C("laptop", "laptop");
        C("смартфон", "smartphone"); C("мобильные", "smartphone"); C("smartphone", "smartphone"); C("mobile", "smartphone");
        C("железо", "cpu"); C("процессор", "cpu"); C("электроника", "cpu"); C("hardware", "cpu"); C("cpu", "cpu");
        C("диски", "hard-drive"); C("диск", "hard-drive"); C("бэкапы", "hard-drive"); C("бекапы", "hard-drive");
        C("резервные копии", "hard-drive"); C("backup", "hard-drive"); C("backups", "hard-drive"); C("disks", "hard-drive");
        C("флешки", "usb"); C("флешка", "usb"); C("usb", "usb");
        C("сеть", "wifi"); C("вайфай", "wifi"); C("wifi", "wifi"); C("network", "wifi");
        C("сетевая инфраструктура", "network"); C("инфраструктура", "network"); C("infrastructure", "network");
        C("удалённое", "trash-2"); C("удаленное", "trash-2"); C("корзина", "trash-2"); C("мусор", "trash-2");
        C("временное", "trash-2"); C("trash", "trash-2"); C("temp", "trash-2"); C("delete", "trash-2");
        C("новости", "newspaper"); C("пресса", "newspaper"); C("news", "newspaper");
        C("маркетинг", "megaphone"); C("реклама", "megaphone"); C("marketing", "megaphone"); C("promo", "megaphone");
        C("аналитика", "chart-column"); C("отчёты", "chart-column"); C("отчеты", "chart-column"); C("статистика", "chart-column");
        C("графики", "chart-column"); C("analytics", "chart-column"); C("reports", "chart-column");
        C("задачи", "clipboard-list"); C("списки", "clipboard-list"); C("чек-листы", "clipboard-list"); C("tasks", "clipboard-list");
        C("todo", "clipboard-list"); C("checklists", "clipboard-list");
        C("презентации", "presentation"); C("презентация", "presentation"); C("слайды", "presentation");
        C("presentations", "presentation"); C("slides", "presentation");
    }

    private static void BuildBrands()
    {
        B("telegram", "telegram", "message-circle"); B("телеграм", "telegram", "message-circle");
        B("телега", "telegram", "message-circle"); B("tg", "telegram", "message-circle");
        B("whatsapp", "whatsapp", "message-circle"); B("ватсап", "whatsapp", "message-circle"); B("вотсап", "whatsapp", "message-circle");
        B("instagram", "instagram", "camera"); B("инстаграм", "instagram", "camera"); B("инста", "instagram", "camera");
        B("youtube", "youtube", "video"); B("ютуб", "youtube", "video");
        B("github", "github", "folder-git-2"); B("гитхаб", "github", "folder-git-2");
        B("gitlab", "gitlab", "folder-git-2"); B("гитлаб", "gitlab", "folder-git-2");
        B("vk", "vk", "message-circle"); B("вк", "vk", "message-circle"); B("вконтакте", "vk", "message-circle"); B("vkontakte", "vk", "message-circle");
        B("discord", "discord", "message-circle"); B("дискорд", "discord", "message-circle");
        B("spotify", "spotify", "headphones"); B("спотифай", "spotify", "headphones");
        B("figma", "figma", "palette"); B("фигма", "figma", "palette");
        B("steam", "steam", "gamepad-2"); B("стим", "steam", "gamepad-2");
        B("notion", "notion", "notebook-pen"); B("ноушн", "notion", "notebook-pen"); B("ношн", "notion", "notebook-pen");
        B("obsidian", "obsidian", "notebook-pen"); B("обсидиан", "obsidian", "notebook-pen");
        B("blender", "blender", "palette"); B("блендер", "blender", "palette");
        B("unity", "unity", "gamepad-2"); B("юнити", "unity", "gamepad-2");
        B("unreal", "unrealengine", "gamepad-2"); B("unreal engine", "unrealengine", "gamepad-2"); B("анрил", "unrealengine", "gamepad-2");
        B("dotnet", "dotnet", "code-xml");
        B("git", "git", "folder-git-2"); B("гит", "git", "folder-git-2");
        B("docker", "docker", "server"); B("докер", "docker", "server");
        B("python", "python", "code-xml"); B("питон", "python", "code-xml"); B("пайтон", "python", "code-xml");
        B("javascript", "javascript", "code-xml"); B("js", "javascript", "code-xml");
        B("typescript", "typescript", "code-xml"); B("ts", "typescript", "code-xml");
        B("react", "react", "code-xml"); B("реакт", "react", "code-xml");
        B("nodejs", "nodedotjs", "code-xml"); B("node.js", "nodedotjs", "code-xml"); B("node", "nodedotjs", "code-xml"); B("нода", "nodedotjs", "code-xml");
        B("gmail", "gmail", "mail"); B("гмейл", "gmail", "mail");
        B("google drive", "googledrive", "cloud"); B("googledrive", "googledrive", "cloud"); B("гугл диск", "googledrive", "cloud");
        B("dropbox", "dropbox", "cloud"); B("дропбокс", "dropbox", "cloud");
        B("onedrive", "onedrive", "cloud"); B("one drive", "onedrive", "cloud"); B("вандрайв", "onedrive", "cloud");
        B("yandex", "yandex", "globe"); B("яндекс", "yandex", "globe");
        B("android", "android", "smartphone"); B("андроид", "android", "smartphone");
        B("linux", "linux", "terminal"); B("линукс", "linux", "terminal");
        B("apple", "apple", "laptop"); B("эпл", "apple", "laptop"); B("mac", "apple", "laptop"); B("мак", "apple", "laptop");
        B("windows", "windows", "monitor"); B("виндовс", "windows", "monitor"); B("винда", "windows", "monitor");
        B("jetbrains", "jetbrains", "code-xml"); B("джетбрейнс", "jetbrains", "code-xml");
        B("intellij", "intellijidea", "code-xml"); B("intellij idea", "intellijidea", "code-xml"); B("интеллидж", "intellijidea", "code-xml");
        B("pycharm", "pycharm", "code-xml"); B("пайчарм", "pycharm", "code-xml");
        B("webstorm", "webstorm", "code-xml"); B("вебсторм", "webstorm", "code-xml");
        B("gimp", "gimp", "image"); B("гимп", "gimp", "image");
        B("inkscape", "inkscape", "palette"); B("инкскейп", "inkscape", "palette");
        B("krita", "krita", "brush"); B("крита", "krita", "brush");
        B("davinci", "davinciresolve", "clapperboard"); B("davinci resolve", "davinciresolve", "clapperboard"); B("давинчи", "davinciresolve", "clapperboard");
        B("trello", "trello", "clipboard-list"); B("трелло", "trello", "clipboard-list");
        B("jira", "jira", "clipboard-list"); B("джира", "jira", "clipboard-list"); B("жира", "jira", "clipboard-list");
        B("slack", "slack", "message-circle"); B("слак", "slack", "message-circle");
        B("zoom", "zoom", "video"); B("зум", "zoom", "video");
        B("miro", "miro", "palette"); B("миро", "miro", "palette");
        B("evernote", "evernote", "notebook-pen"); B("эверноут", "evernote", "notebook-pen");
        B("todoist", "todoist", "clipboard-list"); B("тудуист", "todoist", "clipboard-list");
        B("1password", "1password", "key");
        B("twitch", "twitch", "video"); B("твич", "twitch", "video");
        B("netflix", "netflix", "film"); B("нетфликс", "netflix", "film");
        B("soundcloud", "soundcloud", "music"); B("саундклауд", "soundcloud", "music");
        B("vlc", "vlc", "video");
        B("kodi", "kodi", "tv"); B("коди", "kodi", "tv");

        // Программы, бренды которых нет в актуальном индексе Simple Icons — с запасными встроенными иконками.
        B("photoshop", "adobephotoshop", "palette"); B("фотошоп", "adobephotoshop", "palette"); B("ps", "adobephotoshop", "palette");
        B("word", "microsoftword", "file-text"); B("ворд", "microsoftword", "file-text");
        B("excel", "microsoftexcel", "file-spreadsheet"); B("эксель", "microsoftexcel", "file-spreadsheet");
        B("powerpoint", "microsoftpowerpoint", "presentation"); B("поверпоинт", "microsoftpowerpoint", "presentation");
        B("visual studio", "visualstudio", "code-xml"); B("visualstudio", "visualstudio", "code-xml"); B("вижуал студио", "visualstudio", "code-xml");
        B("vs code", "visualstudiocode", "code-xml"); B("vscode", "visualstudiocode", "code-xml"); B("visual studio code", "visualstudiocode", "code-xml");
        B("teams", "microsoftteams", "users"); B("microsoft teams", "microsoftteams", "users"); B("тимс", "microsoftteams", "users");
        B("ozon", "ozon", "shopping-bag"); B("озон", "ozon", "shopping-bag");
        B("wildberries", "wildberries", "shopping-bag"); B("вайлдберриз", "wildberries", "shopping-bag");
        B("sber", "sber", "credit-card"); B("сбер", "sber", "credit-card"); B("сбербанк", "sber", "credit-card");
        B("tinkoff", "tinkoff", "credit-card"); B("тинькофф", "tinkoff", "credit-card");
    }

    private static void BuildExtensions()
    {
        // Код и разработка
        Ext(".sln", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".csproj", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".vbproj", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".fsproj", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".cs", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".fs", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".vb", IconSources.SimpleIcons, "dotnet", IconSources.Bundled, "code-xml");
        Ext(".unity", IconSources.SimpleIcons, "unity", IconSources.Bundled, "gamepad-2");
        Ext(".unitypackage", IconSources.SimpleIcons, "unity", IconSources.Bundled, "gamepad-2");
        Ext(".prefab", IconSources.SimpleIcons, "unity", IconSources.Bundled, "gamepad-2");
        Ext(".blend", IconSources.SimpleIcons, "blender", IconSources.Bundled, "palette");
        Ext(".blend1", IconSources.SimpleIcons, "blender", IconSources.Bundled, "palette");
        Ext(".fig", IconSources.SimpleIcons, "figma", IconSources.Bundled, "palette");
        Ext(".ipynb", IconSources.Bundled, "code-xml");
        Ext(".ps1", IconSources.Bundled, "terminal");
        Ext(".bat", IconSources.Bundled, "terminal");
        Ext(".cmd", IconSources.Bundled, "terminal");
        Ext(".sh", IconSources.Bundled, "terminal");
        Ext(".apk", IconSources.SimpleIcons, "android", IconSources.Bundled, "smartphone");

        // Документы
        Ext(".docx", IconSources.Bundled, "file-text");
        Ext(".doc", IconSources.Bundled, "file-text");
        Ext(".odt", IconSources.Bundled, "file-text");
        Ext(".rtf", IconSources.Bundled, "file-text");
        Ext(".txt", IconSources.Bundled, "file-text");
        Ext(".md", IconSources.Bundled, "file-text");
        Ext(".pdf", IconSources.Bundled, "file-text");
        Ext(".xlsx", IconSources.Bundled, "file-spreadsheet");
        Ext(".xls", IconSources.Bundled, "file-spreadsheet");
        Ext(".xlsm", IconSources.Bundled, "file-spreadsheet");
        Ext(".ods", IconSources.Bundled, "file-spreadsheet");
        Ext(".csv", IconSources.Bundled, "file-spreadsheet");
        Ext(".pptx", IconSources.Bundled, "presentation");
        Ext(".ppt", IconSources.Bundled, "presentation");
        Ext(".odp", IconSources.Bundled, "presentation");

        // Медиа
        Ext(".mp3", IconSources.Bundled, "music");
        Ext(".flac", IconSources.Bundled, "music");
        Ext(".wav", IconSources.Bundled, "music");
        Ext(".ogg", IconSources.Bundled, "music");
        Ext(".m4a", IconSources.Bundled, "music");
        Ext(".aac", IconSources.Bundled, "music");
        Ext(".mp4", IconSources.Bundled, "video");
        Ext(".mkv", IconSources.Bundled, "video");
        Ext(".avi", IconSources.Bundled, "video");
        Ext(".mov", IconSources.Bundled, "video");
        Ext(".webm", IconSources.Bundled, "video");
        Ext(".wmv", IconSources.Bundled, "video");
        Ext(".jpg", IconSources.Bundled, "image");
        Ext(".jpeg", IconSources.Bundled, "image");
        Ext(".png", IconSources.Bundled, "image");
        Ext(".gif", IconSources.Bundled, "image");
        Ext(".webp", IconSources.Bundled, "image");
        Ext(".bmp", IconSources.Bundled, "image");
        Ext(".tif", IconSources.Bundled, "image");
        Ext(".tiff", IconSources.Bundled, "image");
        Ext(".raw", IconSources.Bundled, "image");
        Ext(".cr2", IconSources.Bundled, "image");
        Ext(".nef", IconSources.Bundled, "image");
        Ext(".arw", IconSources.Bundled, "image");
        Ext(".heic", IconSources.Bundled, "image");
        Ext(".psd", IconSources.Bundled, "palette");
        Ext(".psb", IconSources.Bundled, "palette");
        Ext(".ai", IconSources.Bundled, "palette");
        Ext(".eps", IconSources.Bundled, "palette");
        Ext(".aep", IconSources.Bundled, "clapperboard");
        Ext(".prproj", IconSources.Bundled, "clapperboard");
        Ext(".veg", IconSources.Bundled, "clapperboard");

        // Архивы, данные, прочее
        Ext(".zip", IconSources.Bundled, "archive");
        Ext(".rar", IconSources.Bundled, "archive");
        Ext(".7z", IconSources.Bundled, "archive");
        Ext(".tar", IconSources.Bundled, "archive");
        Ext(".gz", IconSources.Bundled, "archive");
        Ext(".iso", IconSources.Bundled, "hard-drive");
        Ext(".vhd", IconSources.Bundled, "hard-drive");
        Ext(".vhdx", IconSources.Bundled, "hard-drive");
        Ext(".sql", IconSources.Bundled, "database");
        Ext(".db", IconSources.Bundled, "database");
        Ext(".sqlite", IconSources.Bundled, "database");
        Ext(".sqlite3", IconSources.Bundled, "database");
        Ext(".mdb", IconSources.Bundled, "database");
        Ext(".accdb", IconSources.Bundled, "database");
        Ext(".pem", IconSources.Bundled, "key");
        Ext(".key", IconSources.Bundled, "key");
        Ext(".pfx", IconSources.Bundled, "key");
        Ext(".crt", IconSources.Bundled, "key");
        Ext(".cer", IconSources.Bundled, "key");
        Ext(".torrent", IconSources.Bundled, "download");
        Ext(".exe", IconSources.Bundled, "package");
        Ext(".msi", IconSources.Bundled, "package");
    }
}
