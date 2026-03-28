using ModernWpf;
using System;
using System.Collections.Generic;
using System.Text;

namespace YD.Backup.Wpf.FrontModels
{
    public class ThemeRecord
    {
        public int Id { get; set; }
        public string ThemeName { get; set; }
        public ApplicationTheme? ThemeValue { get; set; }
    }
}
