using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Toolbox.Dieline
{
    public sealed class DielineTemplate
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int BoxId { get; set; }
        public string BoxCode { get; set; }
        public string BoxName { get; set; }
        public string SizeSummary { get; set; }
        public string ParamsJson { get; set; }
        public string CreatedUtc { get; set; }
        public string UpdatedUtc { get; set; }

        public DielineTemplate()
        {
            Id = "";
            Name = "";
            BoxCode = "";
            BoxName = "";
            SizeSummary = "";
            ParamsJson = "";
            CreatedUtc = "";
            UpdatedUtc = "";
        }

        public DielineTemplate Clone()
        {
            return new DielineTemplate
            {
                Id = Id,
                Name = Name,
                BoxId = BoxId,
                BoxCode = BoxCode,
                BoxName = BoxName,
                SizeSummary = SizeSummary,
                ParamsJson = ParamsJson,
                CreatedUtc = CreatedUtc,
                UpdatedUtc = UpdatedUtc
            };
        }

        public DielineSpec ToSpec()
        {
            return DielineExporter.DeserializeSpecJson(ParamsJson);
        }
    }

    public sealed class DielineUserLibrary
    {
        public const int MaxRecentBoxes = 16;
        public const string LibraryFileName = "dieline_library.json";

        private sealed class StoreData
        {
            public int SchemaVersion { get; set; }
            public List<string> Favorites { get; set; }
            public List<string> RecentBoxes { get; set; }
            public List<DielineTemplate> Templates { get; set; }

            public StoreData()
            {
                SchemaVersion = 1;
                Favorites = new List<string>();
                RecentBoxes = new List<string>();
                Templates = new List<DielineTemplate>();
            }
        }

        private static readonly object _defaultLock = new object();
        private static DielineUserLibrary _default;

        public static DielineUserLibrary Default
        {
            get
            {
                if (_default == null)
                {
                    lock (_defaultLock)
                    {
                        if (_default == null)
                            _default = new DielineUserLibrary(DefaultPath);
                    }
                }
                return _default;
            }
        }

        public static string DefaultPath
        {
            get
            {
                string explicitDir = Environment.GetEnvironmentVariable("TOOLBOX_CONFIG_DIR");
                if (string.IsNullOrWhiteSpace(explicitDir))
                    explicitDir = Environment.GetEnvironmentVariable("TOOLBOX70_CONFIG_DIR");
                if (!string.IsNullOrWhiteSpace(explicitDir))
                    return Path.Combine(explicitDir.Trim(), LibraryFileName);

                string localOverride = Environment.GetEnvironmentVariable("TOOLBOX_LOCALAPPDATA");
                if (string.IsNullOrWhiteSpace(localOverride))
                    localOverride = Environment.GetEnvironmentVariable("TOOLBOX70_LOCALAPPDATA");
                string localRoot = !string.IsNullOrWhiteSpace(localOverride)
                    ? localOverride.Trim()
                    : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(localRoot, "WangStudio", "Toolbox10", LibraryFileName);
            }
        }

        private readonly object _sync = new object();
        private readonly string _filePath;
        private StoreData _data;

        public event Action Changed;

        public string FilePath { get { return _filePath; } }

        public DielineUserLibrary()
            : this(DefaultPath)
        {
        }

        public DielineUserLibrary(string filePath)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultPath : filePath;
            _data = LoadInternal();
        }

        public void Reload()
        {
            lock (_sync)
            {
                _data = LoadInternal();
            }
            RaiseChanged();
        }

        // ---------------- Favorites ----------------

        public bool ToggleFavorite(int boxId)
        {
            DielineDesign d = DielineCatalog.Get(boxId);
            return ToggleFavorite(d.Code);
        }

        public bool ToggleFavorite(string boxCode)
        {
            string code = NormalizeBoxCode(boxCode);
            if (string.IsNullOrEmpty(code))
                throw new ArgumentException("无效的盒型代码");

            bool nowFav;
            lock (_sync)
            {
                int idx = FindIndexIgnoreCase(_data.Favorites, code);
                if (idx >= 0)
                {
                    _data.Favorites.RemoveAt(idx);
                    nowFav = false;
                }
                else
                {
                    _data.Favorites.Add(code);
                    nowFav = true;
                }
                SaveInternal(_data);
            }
            RaiseChanged();
            return nowFav;
        }

        public bool IsFavorite(int boxId)
        {
            DielineDesign d = DielineCatalog.TryGet(boxId);
            return d != null && IsFavorite(d.Code);
        }

        public bool IsFavorite(string boxCode)
        {
            string code = NormalizeBoxCode(boxCode);
            if (string.IsNullOrEmpty(code)) return false;
            lock (_sync)
            {
                return FindIndexIgnoreCase(_data.Favorites, code) >= 0;
            }
        }

        public List<string> GetFavorites()
        {
            lock (_sync)
            {
                return new List<string>(_data.Favorites);
            }
        }

        // ---------------- Recent Boxes ----------------

        public void RecordRecentBox(int boxId)
        {
            DielineDesign d = DielineCatalog.TryGet(boxId);
            if (d != null) RecordRecentBox(d.Code);
        }

        public void RecordRecentBox(string boxCode)
        {
            string code = NormalizeBoxCode(boxCode);
            if (string.IsNullOrEmpty(code)) return;

            lock (_sync)
            {
                int idx = FindIndexIgnoreCase(_data.RecentBoxes, code);
                if (idx >= 0) _data.RecentBoxes.RemoveAt(idx);
                _data.RecentBoxes.Insert(0, code);
                while (_data.RecentBoxes.Count > MaxRecentBoxes)
                    _data.RecentBoxes.RemoveAt(_data.RecentBoxes.Count - 1);
                SaveInternal(_data);
            }
            RaiseChanged();
        }

        public List<string> GetRecentBoxes()
        {
            lock (_sync)
            {
                return new List<string>(_data.RecentBoxes);
            }
        }

        public void ClearRecentBoxes()
        {
            lock (_sync)
            {
                _data.RecentBoxes.Clear();
                SaveInternal(_data);
            }
            RaiseChanged();
        }

        // ---------------- Custom Templates ----------------

        public DielineTemplate SaveTemplate(string name, DielineSpec spec, string templateId = null)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            string cleanName = (name ?? "").Trim();
            if (cleanName.Length == 0) throw new ArgumentException("模板名称不能为空");
            if (cleanName.Length > 60) cleanName = cleanName.Substring(0, 60);

            // Validate geometry before saving template
            DielineNet built = new DielineNet(spec);
            DielineDesign design = built.Design;
            string json = DielineExporter.SerializeSpecJson(built.Spec);
            string now = DateTime.UtcNow.ToString("o");

            DielineTemplate saved;
            lock (_sync)
            {
                DielineTemplate existing = null;
                if (!string.IsNullOrWhiteSpace(templateId))
                    existing = _data.Templates.FirstOrDefault(t => string.Equals(t.Id, templateId, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    existing.Name = cleanName;
                    existing.BoxId = design.Id;
                    existing.BoxCode = design.Code;
                    existing.BoxName = design.Name;
                    existing.SizeSummary = built.Spec.SizeText;
                    existing.ParamsJson = json;
                    existing.UpdatedUtc = now;
                    saved = existing.Clone();
                }
                else
                {
                    DielineTemplate item = new DielineTemplate
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                        Name = cleanName,
                        BoxId = design.Id,
                        BoxCode = design.Code,
                        BoxName = design.Name,
                        SizeSummary = built.Spec.SizeText,
                        ParamsJson = json,
                        CreatedUtc = now,
                        UpdatedUtc = now
                    };
                    _data.Templates.Insert(0, item);
                    saved = item.Clone();
                }
                SaveInternal(_data);
            }
            RaiseChanged();
            return saved;
        }

        public bool DeleteTemplate(string templateId)
        {
            if (string.IsNullOrWhiteSpace(templateId)) return false;
            bool removed;
            lock (_sync)
            {
                int count = _data.Templates.RemoveAll(t => string.Equals(t.Id, templateId, StringComparison.OrdinalIgnoreCase));
                removed = count > 0;
                if (removed) SaveInternal(_data);
            }
            if (removed) RaiseChanged();
            return removed;
        }

        public bool RenameTemplate(string templateId, string newName)
        {
            if (string.IsNullOrWhiteSpace(templateId)) return false;
            string cleanName = (newName ?? "").Trim();
            if (cleanName.Length == 0) throw new ArgumentException("模板名称不能为空");
            if (cleanName.Length > 60) cleanName = cleanName.Substring(0, 60);

            bool updated = false;
            lock (_sync)
            {
                DielineTemplate item = _data.Templates.FirstOrDefault(t => string.Equals(t.Id, templateId, StringComparison.OrdinalIgnoreCase));
                if (item != null)
                {
                    item.Name = cleanName;
                    item.UpdatedUtc = DateTime.UtcNow.ToString("o");
                    SaveInternal(_data);
                    updated = true;
                }
            }
            if (updated) RaiseChanged();
            return updated;
        }

        public DielineTemplate GetTemplate(string templateId)
        {
            if (string.IsNullOrWhiteSpace(templateId)) return null;
            lock (_sync)
            {
                DielineTemplate item = _data.Templates.FirstOrDefault(t => string.Equals(t.Id, templateId, StringComparison.OrdinalIgnoreCase));
                return item != null ? item.Clone() : null;
            }
        }

        public List<DielineTemplate> GetTemplates()
        {
            lock (_sync)
            {
                return _data.Templates
                    .OrderByDescending(t => t.UpdatedUtc ?? "")
                    .Select(t => t.Clone())
                    .ToList();
            }
        }

        // ---------------- Helpers ----------------

        private static void TryMigrateFromLegacyPath(string targetPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(targetPath)) return;
                string targetDir = Path.GetDirectoryName(targetPath);
                if (string.IsNullOrWhiteSpace(targetDir)) return;
                string dirName = Path.GetFileName(targetDir);
                if (!string.Equals(dirName, "Toolbox10", StringComparison.OrdinalIgnoreCase)) return;
                string companyDir = Path.GetDirectoryName(targetDir);
                if (string.IsNullOrWhiteSpace(companyDir)) return;
                string legacyPath = Path.Combine(companyDir, "Toolbox7", LibraryFileName);
                if (!File.Exists(legacyPath)) return;
                Directory.CreateDirectory(targetDir);
                File.Copy(legacyPath, targetPath, false);
            }
            catch
            {
            }
        }

        private static string NormalizeBoxCode(string boxCode)
        {
            DielineDesign d = DielineCatalog.TryGetByCode(boxCode);
            return d != null ? d.Code : "";
        }

        private static int FindIndexIgnoreCase(List<string> list, string target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private StoreData LoadInternal()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    TryMigrateFromLegacyPath(_filePath);
                }
                if (!File.Exists(_filePath))
                    return new StoreData();
                string json = File.ReadAllText(_filePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return new StoreData();
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                StoreData parsed = ser.Deserialize<StoreData>(json);
                if (parsed == null)
                    return new StoreData();
                if (parsed.Favorites == null) parsed.Favorites = new List<string>();
                if (parsed.RecentBoxes == null) parsed.RecentBoxes = new List<string>();
                if (parsed.Templates == null) parsed.Templates = new List<DielineTemplate>();
                return parsed;
            }
            catch
            {
                return new StoreData();
            }
        }

        private void SaveInternal(StoreData data)
        {
            string dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            string json = ser.Serialize(data);
            string tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(_filePath))
            {
                try
                {
                    File.Replace(tmp, _filePath, null, true);
                    return;
                }
                catch
                {
                    File.Delete(_filePath);
                }
            }
            File.Move(tmp, _filePath);
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null)
            {
                try { handler(); }
                catch { }
            }
        }
    }
}
