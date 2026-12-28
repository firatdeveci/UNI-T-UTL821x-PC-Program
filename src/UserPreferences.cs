using System;
using System.IO;
using System.Text;

namespace UniLoad
{
    public sealed class UserPreferences
    {
        private readonly string path;
        public string Port = "";
        public int Baud = 115200;
        public bool Dark, English;
        public UserPreferences() { }
        public UserPreferences(string file) { path = file; Read(); }
        public static UserPreferences LoadDefault()
        {
            return new UserPreferences(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiratDeveci", "UniLoad", "preferences.ini"));
        }
        private void Read()
        {
            try
            {
                if (!File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int split = line.IndexOf('='); if (split < 0) continue;
                    string key = line.Substring(0, split), value = line.Substring(split + 1); bool flag; int number;
                    if (key == "Port" && value.Length < 100) Port = value;
                    else if (key == "Baud" && Int32.TryParse(value, out number) && number > 0) Baud = number;
                    else if (key == "Dark" && Boolean.TryParse(value, out flag)) Dark = flag;
                    else if (key == "English" && Boolean.TryParse(value, out flag)) English = flag;
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public void Save()
        {
            if (String.IsNullOrEmpty(path)) return;
            string directory = Path.GetDirectoryName(Path.GetFullPath(path)); Directory.CreateDirectory(directory);
            string temporary = path + ".tmp";
            File.WriteAllLines(temporary, new[] { "Port=" + Port, "Baud=" + Baud, "Dark=" + Dark, "English=" + English }, new UTF8Encoding(true));
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
    }
}
