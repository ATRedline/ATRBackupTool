using ModernWpf;
using System;
using System.Collections.Generic;
using System.Text;
using YD.Backup.Wpf.FrontModels;

namespace YD.Backup.Wpf.Helpers
{
    public static class ThemesHelper
    {
        public static ThemeRecord[] ThemesRecords => [
            new ThemeRecord { Id = 0, ThemeName = "Автоматически", ThemeValue = null },
            new ThemeRecord { Id = 1, ThemeName = "Светлая тема", ThemeValue = ApplicationTheme.Light },
            new ThemeRecord { Id = 2, ThemeName = "Тёмная тема", ThemeValue = ApplicationTheme.Dark },
        ];
    }
}
