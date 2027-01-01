using System;
using System.Collections.Generic;

namespace DeskWidgets;

/// <summary>The few texts that say where things are on a computer, as they are on a Mac (<see cref="Lang.Local"/>).</summary>
internal static class Words
{
    private static readonly string[] Codes = { "en", "zh", "hi", "es", "ar", "fr", "he" };

    internal static readonly Dictionary<string, string[]> Table = new()
    {
        ["Free on C:"] = new[] { "Free space", "可用空间", "खाली जगह", "Espacio libre", "المساحة المتاحة", "Espace libre", "מקום פנוי" },
        ["Open at login"] = new[] { "Open at login", "登录时打开", "लॉगिन करने पर खोलें", "Abrir al iniciar sesión", "الفتح عند تسجيل الدخول", "Ouvrir à la connexion", "פתיחה עם הכניסה למק" }, // Only here.
        // A Mac lets no app read or change it: the button opens its settings.
        ["Do Not Disturb: on"] = DoNotDisturb, ["Do Not Disturb: off"] = DoNotDisturb,
        ["Edit this note from the tray icon"] = new[] { "Edit this note from the icon in the menu bar", "可从菜单栏图标编辑此便笺", "मेन्यू बार के आइकन से यह नोट बदलें", "Edita esta nota desde el icono de la barra de menús", "عدّل هذه الملاحظة من الأيقونة في شريط القوائم", "Modifiez cette note depuis l’icône de la barre des menus", "אפשר לערוך את הפתק מהסמל שבשורת התפריטים" },
        ["Everything is in the tray"] = new[] { "Everything is in the menu bar", "一切都在菜单栏中", "सब कुछ मेन्यू बार में है", "Todo está en la barra de menús", "كل شيء في شريط القوائم", "Tout est dans la barre des menus", "הכול נמצא בשורת התפריטים" },
        ["Right-click the purple DeskWidgets icon near the Windows clock. If you do not see it, press the small arrow there."] = new[]
        {
            "Click the icon with the four squares at the top of the screen, near the clock.",
            "点击屏幕顶部时钟旁边的四方格图标。",
            "स्क्रीन के ऊपर, घड़ी के पास, चार चौकोर वाले आइकन पर क्लिक करें।",
            "Haz clic en el icono de los cuatro cuadrados, en la parte superior de la pantalla, cerca del reloj.",
            "انقر أيقونة المربعات الأربعة أعلى الشاشة، بالقرب من الساعة.",
            "Cliquez sur l’icône aux quatre carrés en haut de l’écran, près de l’horloge.",
            "לוחצים על הסמל עם ארבעת הריבועים בראש המסך, ליד השעון.",
        },
    };
    private static string[] DoNotDisturb => new[] { "Do Not Disturb…", "勿扰模式…", "परेशान न करें…", "No molestar…", "عدم الإزعاج…", "Ne pas déranger…", "נא לא להפריע…" };

    public static string? Find(string language, string english) => Table.TryGetValue(english, out var words) && Array.IndexOf(Codes, language) is >= 0 and var i ? words[i] : null;
}
