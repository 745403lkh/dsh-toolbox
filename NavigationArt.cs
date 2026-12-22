using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WpfShell
{
    // Shared 32-unit grid. A dark outer stroke stays readable over the selected cyan row.
    internal static class NavigationArt
    {
        internal static void AddTo(ResourceDictionary palette, ThemeKind selected)
        {
            foreach (string key in new[] { "overview", "plugin", "safety", "backup", "web", "diagnose",
                "log", "repair", "sessionedit", "install", "hud", "about", "settings", "exit" })
            {
                if (selected == ThemeKind.MC && key != "sessionedit")
                {
                    var sprite = new BitmapImage(new Uri("pack://application:,,,/icons/mc-" + key + ".png"));
                    sprite.Freeze();
                    palette["Icon." + key] = palette["TitleIcon." + key] = sprite;
                    continue;
                }
                ImageSource icon = selected == ThemeKind.Classic && key != "about" && key != "settings" && key != "exit" && key != "sessionedit"
                    ? new BitmapImage(new Uri("pack://application:,,,/icons/" + key + ".png"))
                    : Draw(key, whale: selected == ThemeKind.Whale);
                icon.Freeze();
                palette["Icon." + key] = icon;
                if (selected == ThemeKind.Whale)
                {
                    palette["TitleIcon." + key] = icon;
                    var active = Draw(key, true, true);
                    active.Freeze();
                    palette["Selected." + key] = active;
                }
                if (selected == ThemeKind.BA)
                {
                    var titleIcon = Draw(key, true);
                    titleIcon.Freeze();
                    palette["TitleIcon." + key] = titleIcon;
                }
            }
        }

        private static DrawingImage Draw(string key, bool onDark = false, bool whale = false)
        {
            var group = new DrawingGroup();
            Brush ink = onDark ? Brushes.White : new SolidColorBrush(Color.FromRgb(30, 63, 95));
            Brush blue = new SolidColorBrush(Color.FromRgb(78, 202, 250));
            Brush gold = new SolidColorBrush(Color.FromRgb(255, 212, 62));
            Brush white = onDark ? new SolidColorBrush(Color.FromRgb(32, 57, 86)) : Brushes.White;
            if (whale && !onDark)
            {
                ink = new SolidColorBrush(Color.FromRgb(45, 102, 232));
                blue = gold = new SolidColorBrush(Color.FromRgb(185, 217, 255));
            }
            using var dc = group.Open();
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
            void Shape(string data, Brush fill = null, double width = 2)
            {
                var pen = new Pen(ink, width) { LineJoin = PenLineJoin.Round,
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(fill, pen, Geometry.Parse(data));
            }
            void Dot(int x, int y, double radius, Brush fill) =>
                dc.DrawEllipse(fill, new Pen(ink, 1.8), new Point(x, y), radius, radius);

            switch (key)
            {
                case "overview":
                    Shape("M4 6H14V15H4Z M4 19H14V28H4Z M18 19H28V28H18Z", white);
                    Shape("M4 19H14V28H4Z", blue);
                    Shape("M23 2L30 9 23 16 16 9Z", gold);
                    break;
                case "plugin":
                    Shape("M10 10V4H13V10 M20 10V4H23V10 M16 22V25Q16 29 11 29H8", white);
                    Shape("M6 10H27V14H25V18Q25 24 16 24Q8 24 8 18V14H6Z", white);
                    Shape("M6 10H27V14H6Z", blue);
                    Shape("M17 15L13 19H17L15 22 20 18H16Z", gold, 1.1);
                    break;
                case "safety":
                    Shape("M16 3L28 7V15Q28 24 16 30Q4 24 4 15V7Z", white);
                    Shape("M16 7L24 10V15Q24 21 16 25Q8 21 8 15V10Z", blue, 1.4);
                    Shape("M11 15L15 19 21 12", null, 2.5);
                    break;
                case "backup":
                    Shape("M5 11H27V28H5Z", white);
                    Shape("M3 5H29V12H3Z", blue);
                    Shape("M12 16H20 M11 23H6 M6 23L9 20 M6 23L9 26");
                    Dot(24,23,6,gold);
                    Shape("M24 20V23L27 24",null,1.5);
                    break;
                case "web":
                    Dot(16,16,13,white);
                    Shape("M16 3C8 10 8 22 16 29C24 22 24 10 16 3Z",blue,1.6);
                    Shape("M4 12H28 M4 20H28",null,1.6);
                    Shape("M19 17L30 21 25 23 23 29Z",gold,1.6);
                    break;
                case "diagnose":
                    Shape("M19 21L23 17 30 25 26 29Z", blue);
                    Dot(14,14,11,white);
                    Shape("M5 15H10L13 9 16 19 19 14H23",null,2.2);
                    break;
                case "log":
                    Shape("M6 3H20L27 10V29H6Z",white);
                    Shape("M20 3V11H27Z",blue,1.5);
                    Shape("M10 10H15 M10 15H22 M10 20H18 M10 25H16");
                    Shape("M23 18L29 24 23 30 17 24Z",gold,1.6);
                    break;
                case "repair":
                    Shape("M5 4L10 6 11 10 26 25 23 28 8 13 5 12 3 7Z",white);
                    Shape("M17 19L9 28Q6 31 3 27Q2 25 5 22L14 14Q12 3 23 3L18 9 23 14 29 8Q30 19 17 19Z",blue);
                    Dot(7,25,1.5,white);
                    break;
                case "sessionedit":
                    Shape("M5 4H19L27 12V28H5Z", white);
                    Shape("M19 4V12H27Z", blue, 1.5);
                    Shape("M10 17H19 M10 21H19 M10 25H16");
                    Shape("M23 18L29 24 23 30 17 24Z", gold, 1.5);
                    break;
                case "install":
                    Shape("M3 19H29V28H3Z",white);
                    Shape("M12 3H20V11H26L16 22 6 11H12Z",blue);
                    Dot(24,24,1.5,gold);
                    break;
                case "hud":
                    Shape("M3 5H29V23H3Z M11 27H21 M16 23V27",white);
                    Shape("M3 5H29V10H3Z",blue);
                    Shape("M12 14H30V25H24L19 29V25H12Z",blue,1.7);
                    Shape("M16 19H17 M21 19H22 M26 19H27");
                    break;
                case "settings":
                    Shape("M4 8H28 M4 16H28 M4 24H28");
                    Dot(11,8,3,white); Dot(22,16,3,blue); Dot(13,24,3,gold);
                    break;
                case "exit":
                    Shape("M16 5H5V27H16Z",white);
                    Shape("M11 13H21V8L30 16 21 24V19H11Z",blue);
                    break;
                case "about":
                    Dot(16,16,13,blue); Dot(16,10,1.5,white);
                    Shape("M13 15H16V23 M13 23H19");
                    break;
            }
            return new DrawingImage(group);
        }
    }
}
