using MaterialSkin;
using MaterialSkin.Controls;

namespace AutoService.App
{
    /// <summary>
    /// Утилита для управления темой MaterialSkin во всём приложении.
    /// </summary>
    public static class ThemeManager
    {
        private static MaterialSkinManager _mgr => MaterialSkinManager.Instance;

        /// <summary>Применяет светлую тему и базовую цветовую схему ко всем формам.</summary>
        public static void InitLight()
        {
            _mgr.Theme = MaterialSkinManager.Themes.LIGHT;
            _mgr.ColorScheme = new ColorScheme(
                Primary.BlueGrey800,  // primary
                Primary.BlueGrey900,  // dark primary
                Primary.BlueGrey500,  // light primary
                Accent.LightBlue200,  // accent
                TextShade.WHITE
            );
        }

        /// <summary>Применяет тёмную тему и базовую схему.</summary>
        public static void InitDark()
        {
            _mgr.Theme = MaterialSkinManager.Themes.DARK;
            _mgr.ColorScheme = new ColorScheme(
                Primary.BlueGrey800,
                Primary.BlueGrey900,
                Primary.BlueGrey500,
                Accent.LightBlue200,
                TextShade.WHITE
            );
        }

        /// <summary>Переключает между светлой/тёмной темой на лету.</summary>
        public static void ToggleTheme()
        {
            if (_mgr.Theme == MaterialSkinManager.Themes.LIGHT) InitDark();
            else InitLight();
        }

        /// <summary>Подключает форму к менеджеру тем (вызывать в конструкторе формы).</summary>
        public static void Attach(MaterialForm form)
        {
            _mgr.AddFormToManage(form);
        }

        /// <summary>Отключает форму (обычно не требуется, но пригодится при длинной жизни менеджера).</summary>
        public static void Detach(MaterialForm form)
        {
            _mgr.RemoveFormToManage(form);
        }
    }
}
