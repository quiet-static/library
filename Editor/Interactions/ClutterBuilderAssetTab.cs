using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace QuietStatic.Toolkit.Editor.Interactions
{
    public sealed partial class ClutterBuilderWindow
    {
        private const string SharedAssetFolder = "Packages/com.quiet-static.asset-library";
        private const int AssetPageSize = 20;

        [SerializeField] private string assetSearch = string.Empty;
        [SerializeField] private string viewedFolder;

        private string assetFolder;
        private string indexedFolder;
        private string appliedAssetSearch;
        private bool validAssetFolder;
        private DefaultAsset assetFolderObject;
        private AssetEntry[] assetIndex = Array.Empty<AssetEntry>();
        private AssetEntry[] assetMatches = Array.Empty<AssetEntry>();
        private string[] viewedSubfolders = Array.Empty<string>();
        private int assetPage;
        private GUIStyle assetNameStyle;
        private GUIStyle assetPathStyle;
        private Texture folderIcon;

        private static string AssetFolderPreferenceKey => "QuietStatic.ClutterBuilder.AssetFolder." + Application.dataPath;
        private static string DefaultAssetFolder => IsAssetFolder(SharedAssetFolder) ? SharedAssetFolder : "Assets";

        private static bool IsAssetFolder(string path) => AssetDatabase.IsValidFolder(path) ||
            (path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase) &&
             PackageInfo.GetAllRegisteredPackages().Any(package =>
                 string.Equals(package.assetPath, path, StringComparison.OrdinalIgnoreCase)));

        private void OnProjectChange()
        {
            indexedFolder = null;
            if (tab == 3) Repaint();
        }

        private void DrawAssets()
        {
            assetFolder ??= EditorPrefs.GetString(AssetFolderPreferenceKey, DefaultAssetFolder);
            RefreshAssetIndex();

            using (var change = new EditorGUI.ChangeCheckScope())
            {
                var folder = (DefaultAsset)EditorGUI.ObjectField(EditorGUILayout.GetControlRect(),
                    new GUIContent("Search Folder", "Drop or choose a folder from the Project window."),
                    assetFolderObject, typeof(DefaultAsset), false);
                if (change.changed)
                {
                    string path = folder != null ? AssetDatabase.GetAssetPath(folder) : string.Empty;
                    if (path.Length == 0 || IsAssetFolder(path)) SetAssetFolder(path);
                    else SetMessage("Choose a folder in the Project window.", MessageType.Warning);
                }
            }

            Rect pathField = EditorGUILayout.GetControlRect();
            var reset = new Rect(pathField.xMax - 54f, pathField.y, 54f, pathField.height);
            pathField.xMax = reset.xMin - 4f;
            string folderPath = EditorGUI.DelayedTextField(pathField,
                new GUIContent("Folder Path", "Enter a project-relative path under Assets or Packages."), assetFolder);
            if (folderPath != assetFolder) SetAssetFolder(folderPath);
            if (GUI.Button(reset, new GUIContent("Reset", "Use the default asset library folder."))) SetAssetFolder(string.Empty);

            RefreshAssetIndex();
            if (!validAssetFolder)
            {
                EditorGUILayout.HelpBox("Enter an existing Unity folder under Assets or Packages.", MessageType.Warning);
                return;
            }

            EditorGUILayout.Space();
            DrawAssetNavigation();
            Rect searchField = EditorGUILayout.GetControlRect();
            GUI.Label(new Rect(searchField.x, searchField.y, 52f, searchField.height),
                new GUIContent("Search", "Find prefabs and models in this folder and its subfolders."));
            searchField.xMin += 52f;
            assetSearch = GUI.TextField(searchField, assetSearch, EditorStyles.toolbarSearchField);

            FilterAssetIndex();
            int total = viewedSubfolders.Length + assetMatches.Length;
            if (total == 0)
            {
                EditorGUILayout.HelpBox(string.IsNullOrWhiteSpace(assetSearch)
                    ? "This folder contains no prefabs or models."
                    : "No prefabs or models match your search.", MessageType.Info);
                return;
            }

            int first = assetPage * AssetPageSize;
            int last = Mathf.Min(first + AssetPageSize, total);
            DrawAssetPages(first, last, total);
            bool canPlace = ClutterPlacementMode.CanEnable;
            for (int index = first; index < last; index++)
            {
                if (index < viewedSubfolders.Length)
                {
                    if (DrawAssetFolderRow(viewedSubfolders[index])) return;
                }
                else DrawAssetRow(assetMatches[index - viewedSubfolders.Length], canPlace);
            }
        }

        private void SetAssetFolder(string value)
        {
            string path = value.Trim().Replace('\\', '/').TrimEnd('/');
            if (path.Length == 0)
            {
                EditorPrefs.DeleteKey(AssetFolderPreferenceKey);
                path = DefaultAssetFolder;
            }
            else EditorPrefs.SetString(AssetFolderPreferenceKey, path);
            if (path == assetFolder) return;
            assetFolder = path;
            BrowseAssetFolder(path);
        }

        private void RefreshAssetIndex()
        {
            if (indexedFolder == assetFolder) return;
            indexedFolder = assetFolder;
            appliedAssetSearch = null;
            validAssetFolder = IsAssetFolder(assetFolder);
            assetFolderObject = validAssetFolder ? AssetDatabase.LoadAssetAtPath<DefaultAsset>(assetFolder) : null;
            string prefix = assetFolder + "/";
            assetIndex = validAssetFolder
                ? AssetDatabase.GetAllAssetPaths()
                    .Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(GameObject))
                    .Select(path => new AssetEntry(path))
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(entry => entry.Path, StringComparer.Ordinal)
                    .ToArray()
                : Array.Empty<AssetEntry>();
            if (string.IsNullOrEmpty(viewedFolder) || !viewedFolder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                viewedFolder = assetFolder;

            while (viewedFolder.Length > assetFolder.Length)
            {
                string viewedPrefix = viewedFolder + "/";
                if (assetIndex.Any(entry => entry.Path.StartsWith(viewedPrefix, StringComparison.OrdinalIgnoreCase))) break;
                viewedFolder = viewedFolder.Substring(0, viewedFolder.LastIndexOf('/'));
            }
        }

        private void FilterAssetIndex()
        {
            if (appliedAssetSearch == assetSearch) return;
            appliedAssetSearch = assetSearch;
            assetPage = 0;
            string prefix = viewedFolder + "/";
            IEnumerable<AssetEntry> entries = assetIndex.Where(entry =>
                entry.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            string[] terms = assetSearch.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length > 0)
            {
                viewedSubfolders = Array.Empty<string>();
                assetMatches = entries.Where(entry =>
                    terms.All(term => entry.Path.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
                return;
            }

            var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var directAssets = new List<AssetEntry>();
            foreach (AssetEntry entry in entries)
            {
                int separator = entry.Path.IndexOf('/', prefix.Length);
                if (separator < 0) directAssets.Add(entry);
                else folders.Add(entry.Path.Substring(0, separator));
            }

            viewedSubfolders = folders.ToArray();
            assetMatches = directAssets.ToArray();
        }

        private void DrawAssetNavigation()
        {
            Rect row = EditorGUILayout.GetControlRect(false);
            var root = new Rect(row.xMax - 46f, row.y, 46f, row.height);
            var up = new Rect(root.xMin - 40f, row.y, 36f, row.height);
            var label = new Rect(row.x, row.y, 70f, row.height);
            var path = new Rect(label.xMax, row.y, up.xMin - label.xMax - 4f, row.height);
            bool atRoot = viewedFolder.Length == assetFolder.Length;
            string pathLabel = atRoot ? "Library root" : viewedFolder.Substring(assetFolder.Length + 1);
            assetPathStyle ??= new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Ellipsis };
            GUI.Label(label, "Browsing");
            GUI.Label(path, new GUIContent(pathLabel, viewedFolder), assetPathStyle);

            using (new EditorGUI.DisabledScope(atRoot))
            {
                if (GUI.Button(up, new GUIContent("Up", "Browse the parent folder.")))
                    BrowseAssetFolder(viewedFolder.Substring(0, viewedFolder.LastIndexOf('/')));
                if (GUI.Button(root, new GUIContent("Root", "Browse the configured Search Folder.")))
                    BrowseAssetFolder(assetFolder);
            }
        }

        private bool DrawAssetFolderRow(string folder)
        {
            const float padding = 5f;
            float line = EditorGUIUtility.singleLineHeight;
            Rect row = EditorGUILayout.GetControlRect(false, line + padding * 2f);
            GUI.Box(row, GUIContent.none, EditorStyles.helpBox);
            var open = new Rect(row.xMax - padding - 60f, row.y + padding, 60f, line);
            var label = new Rect(row.x + padding, row.y + padding, open.xMin - row.x - padding * 2f, line);
            assetNameStyle ??= new GUIStyle(EditorStyles.boldLabel) { clipping = TextClipping.Ellipsis };
            folderIcon ??= EditorGUIUtility.IconContent("Folder Icon").image;
            GUI.Label(label, new GUIContent(folder.Substring(folder.LastIndexOf('/') + 1), folderIcon, folder), assetNameStyle);
            if (!GUI.Button(open, "Open")) return false;

            BrowseAssetFolder(folder);
            return true;
        }

        private void BrowseAssetFolder(string path)
        {
            viewedFolder = path;
            appliedAssetSearch = null;
            message = null;
            scroll = Vector2.zero;
        }

        private void DrawAssetPages(int first, int last, int total)
        {
            Rect toolbar = EditorGUILayout.GetControlRect(false);
            GUI.Box(toolbar, GUIContent.none, EditorStyles.toolbar);
            var next = new Rect(toolbar.xMax - 49f, toolbar.y, 49f, toolbar.height);
            var previous = new Rect(next.xMin - 63f, toolbar.y, 63f, toolbar.height);
            GUI.Label(new Rect(toolbar.x + 5f, toolbar.y, previous.xMin - toolbar.x - 9f, toolbar.height),
                $"{first + 1}–{last} of {total}", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(first == 0))
                if (GUI.Button(previous, "Previous", EditorStyles.toolbarButton)) ChangeAssetPage(-1);
            using (new EditorGUI.DisabledScope(last == total))
                if (GUI.Button(next, "Next", EditorStyles.toolbarButton)) ChangeAssetPage(1);
        }

        private void ChangeAssetPage(int step)
        {
            assetPage += step;
            scroll = Vector2.zero;
        }

        private void DrawAssetRow(AssetEntry entry, bool canPlace)
        {
            const float padding = 5f;
            const float buttonWidth = 60f;
            float line = EditorGUIUtility.singleLineHeight;
            Rect row = EditorGUILayout.GetControlRect(false, line * 2f + padding * 2f);
            GUI.Box(row, GUIContent.none, EditorStyles.helpBox);

            float buttonY = row.y + (row.height - line) * 0.5f;
            var queue = new Rect(row.xMax - padding - buttonWidth, buttonY, buttonWidth, line);
            var place = new Rect(queue.xMin - padding - buttonWidth, buttonY, buttonWidth, line);
            var label = new Rect(row.x + padding, row.y + padding, place.xMin - row.x - padding * 2f, line);
            assetNameStyle ??= new GUIStyle(EditorStyles.boldLabel) { clipping = TextClipping.Ellipsis };
            assetPathStyle ??= new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Ellipsis };
            EditorGUI.LabelField(label, new GUIContent(entry.Name, entry.Path), assetNameStyle);
            label.y += line;
            string relativePath = entry.Path.Substring(viewedFolder.Length + 1);
            EditorGUI.LabelField(label, new GUIContent(relativePath, entry.Path), assetPathStyle);

            using (new EditorGUI.DisabledScope(!canPlace))
                if (GUI.Button(place, new GUIContent("Place", "Start Scene view placement with this prop.")))
                    UseSearchAsset(entry, true);
            if (GUI.Button(queue, new GUIContent("Queue", "Add this prop to the Build Prefab queue.")))
                UseSearchAsset(entry, false);
        }

        private void UseSearchAsset(AssetEntry entry, bool place)
        {
            var prefab = AssetDatabase.LoadMainAssetAtPath(entry.Path) as GameObject;
            if (!IsPrefabAsset(prefab))
            {
                indexedFolder = null;
                SetMessage($"Could not load {entry.Name} as a prefab or model.", MessageType.Warning);
                return;
            }

            if (place)
            {
                placementPrefab = prefab;
                Run(() => ClutterPlacementMode.Enable(prefab));
                return;
            }

            QueueSources(new[] { prefab });
            SetMessage($"{entry.Name} is queued in Build Prefab.", MessageType.Info);
        }

        private readonly struct AssetEntry
        {
            internal readonly string Path;
            internal readonly string Name;

            internal AssetEntry(string path)
            {
                Path = path;
                Name = System.IO.Path.GetFileNameWithoutExtension(path);
            }
        }
    }
}
