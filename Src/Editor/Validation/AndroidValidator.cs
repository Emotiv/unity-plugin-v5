using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace Emotiv.Cortex.Editor.Validation
{
    public class AndroidValidator : IValidator
    {
        private const string ManifestRelativePath = "Plugins/Android/AndroidManifest.xml";
        private const string GradleRelativePath = "Plugins/Android/mainTemplate.gradle";
        private const string AndroidNs = "http://schemas.android.com/apk/res/android";
        private const string UniWebViewActivityName = "com.onevcat.uniwebview.UniWebViewAuthenticationActivity";

        private static readonly string[] RequiredPermissions =
        {
            "android.permission.INTERNET",
            "android.permission.WRITE_EXTERNAL_STORAGE",
            "android.permission.BLUETOOTH",
            "android.permission.BLUETOOTH_ADMIN",
            "android.permission.BLUETOOTH_SCAN",
            "android.permission.BLUETOOTH_CONNECT",
            "android.permission.ACCESS_FINE_LOCATION",
            "android.permission.ACCESS_COARSE_LOCATION"
        };

        // Permissions that require android:maxSdkVersion="30" (legacy Bluetooth)
        private static readonly HashSet<string> PermissionsWithMaxSdk30 = new HashSet<string>
        {
            "android.permission.BLUETOOTH",
            "android.permission.BLUETOOTH_ADMIN"
        };

        private readonly Func<string> _getClientId;
        private readonly List<ValidationItem> _items;
        private bool _manifestExists;
        private bool _gradleExists;

        public string SectionTitle => "Android Validation";
        public PlatformStatus Status { get; private set; } = PlatformStatus.SetupRequired;
        public IReadOnlyList<ValidationItem> Items => _items;

        public bool HasFixes =>
            (_manifestExists && (!_items[2].IsPassed || !_items[3].IsPassed)) ||
            (_gradleExists && !_items[4].IsPassed);

        public AndroidValidator(Func<string> getClientId)
        {
            _getClientId = getClientId;

            _items = new List<ValidationItem>
            {
                // 0: manifest file exists
                new ValidationItem(
                    "AndroidManifest.xml configured",
                    "Custom Main Manifest is not enabled. In Unity, go to Edit \u2192 Project Settings \u2192 Player \u2192 Android \u2192 Publishing Settings and enable 'Custom Main Manifest'."),

                // 1: gradle file exists
                new ValidationItem(
                    "mainTemplate.gradle configured",
                    "Custom Main Gradle Template is not enabled. In Unity, go to Edit \u2192 Project Settings \u2192 Player \u2192 Android \u2192 Publishing Settings and enable 'Custom Main Gradle Template'."),

                // 2: all required permissions
                new ValidationItem(
                    "Required permissions configured",
                    "One or more required permissions are missing from AndroidManifest.xml."),

                // 3: UniWebView activity with deeplink
                new ValidationItem(
                    "UniWebView Activity configured",
                    "UniWebViewAuthenticationActivity is missing or misconfigured in AndroidManifest.xml. Required for OAuth deeplink login."),

                // 4: manifestPlaceholders in gradle
                new ValidationItem(
                    "Manifest Placeholders configured",
                    "manifestPlaceholders with customScheme are missing from mainTemplate.gradle. Required for OAuth deeplink routing.")
            };
        }

        public void Validate()
        {
            string manifestPath = GetManifestPath();
            string gradlePath = GetGradlePath();

            _manifestExists = File.Exists(manifestPath);
            _gradleExists = File.Exists(gradlePath);

            _items[0].IsPassed = _manifestExists;
            _items[1].IsPassed = _gradleExists;

            if (_manifestExists)
            {
                string content = File.ReadAllText(manifestPath);

                var missing = GetMissingPermissions(content);
                _items[2].IsPassed = missing.Count == 0;
                _items[2].FailDescription = missing.Count > 0
                    ? "Missing permissions:\n\u2022 " + string.Join("\n\u2022 ", missing)
                    : "One or more required permissions are missing from AndroidManifest.xml.";

                _items[3].IsPassed = content.Contains(UniWebViewActivityName)
                                     && content.Contains("android:host=\"authorize\"");
            }
            else
            {
                _items[2].IsPassed = false;
                _items[3].IsPassed = false;
            }

            if (_gradleExists)
            {
                string gradle = File.ReadAllText(gradlePath);
                _items[4].IsPassed = gradle.Contains("customScheme");
            }
            else
            {
                _items[4].IsPassed = false;
            }

            bool allPassed = true;
            foreach (var item in _items)
                if (!item.IsPassed) { allPassed = false; break; }

            Status = allPassed ? PlatformStatus.Ready : PlatformStatus.SetupRequired;
        }

        public void FixAll()
        {
            if (_manifestExists)
                PatchManifest(GetManifestPath());

            if (_gradleExists)
                PatchGradle(GetGradlePath());

            AssetDatabase.Refresh();
            Validate();
        }

        // ---- Private helpers ----

        private static string GetManifestPath() =>
            Path.Combine(Application.dataPath, ManifestRelativePath);

        private static string GetGradlePath() =>
            Path.Combine(Application.dataPath, GradleRelativePath);

        private static List<string> GetMissingPermissions(string content)
        {
            var missing = new List<string>();
            foreach (var perm in RequiredPermissions)
                if (!content.Contains(perm)) missing.Add(perm);
            return missing;
        }

        // ---- Manifest patching ----

        private void PatchManifest(string manifestPath)
        {
            XmlDocument doc = new XmlDocument();
            doc.Load(manifestPath);

            XmlNamespaceManager nsMgr = new XmlNamespaceManager(doc.NameTable);
            nsMgr.AddNamespace("android", AndroidNs);

            XmlElement root = doc.DocumentElement;

            // Add any missing permissions
            foreach (var perm in RequiredPermissions)
            {
                string xpath = $"uses-permission[@android:name='{perm}']";
                if (root.SelectSingleNode(xpath, nsMgr) != null)
                    continue;

                XmlElement permEl = doc.CreateElement("uses-permission");
                permEl.SetAttribute("name", AndroidNs, perm);

                if (PermissionsWithMaxSdk30.Contains(perm))
                    permEl.SetAttribute("maxSdkVersion", AndroidNs, "30");

                root.AppendChild(permEl);
            }

            // Ensure <application> element exists
            XmlElement appEl = (XmlElement)root.SelectSingleNode("application");
            if (appEl == null)
            {
                appEl = doc.CreateElement("application");
                root.AppendChild(appEl);
            }

            // Add UniWebView activity if missing
            string activityXPath = $"activity[@android:name='{UniWebViewActivityName}']";
            if (appEl.SelectSingleNode(activityXPath, nsMgr) == null)
                AddUniWebViewActivity(doc, appEl);

            XmlWriterSettings ws = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "    ",
                NewLineChars = "\n",
                NewLineHandling = NewLineHandling.Replace
            };

            using (XmlWriter writer = XmlWriter.Create(manifestPath, ws))
                doc.Save(writer);
        }

        private static void AddUniWebViewActivity(XmlDocument doc, XmlElement appEl)
        {
            XmlElement activity = doc.CreateElement("activity");
            activity.SetAttribute("name", AndroidNs, UniWebViewActivityName);
            activity.SetAttribute("exported", AndroidNs, "true");
            activity.SetAttribute("launchMode", AndroidNs, "singleTask");

            XmlElement filter = doc.CreateElement("intent-filter");

            XmlElement action = doc.CreateElement("action");
            action.SetAttribute("name", AndroidNs, "android.intent.action.VIEW");
            filter.AppendChild(action);

            XmlElement catDefault = doc.CreateElement("category");
            catDefault.SetAttribute("name", AndroidNs, "android.intent.category.DEFAULT");
            filter.AppendChild(catDefault);

            XmlElement catBrowsable = doc.CreateElement("category");
            catBrowsable.SetAttribute("name", AndroidNs, "android.intent.category.BROWSABLE");
            filter.AppendChild(catBrowsable);

            XmlElement data = doc.CreateElement("data");
            data.SetAttribute("scheme", AndroidNs, "${customScheme}");
            data.SetAttribute("host", AndroidNs, "authorize");
            filter.AppendChild(data);

            activity.AppendChild(filter);
            appEl.AppendChild(activity);
        }

        // ---- Gradle patching ----

        private void PatchGradle(string gradlePath)
        {
            string content = File.ReadAllText(gradlePath);

            if (content.Contains("customScheme"))
                return; // already configured

            string clientId = _getClientId?.Invoke() ?? "";
            string block = BuildManifestPlaceholdersBlock(clientId);

            int insertAt = FindDefaultConfigClosingBrace(content);
            if (insertAt >= 0)
            {
                content = content.Insert(insertAt, "\n" + block + "\n        ");
            }
            else
            {
                // defaultConfig block not found — append a standalone block at the end
                content +=
                    "\n// Added by Emotiv Cortex SDK — manifest placeholders for OAuth deeplink\n" +
                    "android {\n    defaultConfig {\n" + block + "\n    }\n}\n";
            }

            File.WriteAllText(gradlePath, content);
        }

        private static string BuildManifestPlaceholdersBlock(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return
                    "        // TODO: Configure Client ID in the Emotiv Cortex SDK Settings window\n" +
                    "        // manifestPlaceholders = ['customScheme': 'emotiv-<md5_of_client_id>', 'appAuthRedirectScheme': '']";
            }

            return
                $"        String client_id = \"{clientId}\"\n" +
                "        if (client_id.isEmpty()) {\n" +
                "            System.err << \"You need to config value for client_id\"\n" +
                "        }\n" +
                "        else {\n" +
                "            String value = client_id.md5()\n" +
                "            manifestPlaceholders = [\n" +
                "                    'customScheme': 'emotiv-' + value,\n" +
                "                    \"appAuthRedirectScheme\": \"\"\n" +
                "            ]\n" +
                "        }";
        }

        /// <summary>
        /// Returns the index of the closing brace of the first <c>defaultConfig { }</c> block,
        /// or -1 if not found.
        /// </summary>
        private static int FindDefaultConfigClosingBrace(string content)
        {
            int start = content.IndexOf("defaultConfig", StringComparison.Ordinal);
            if (start < 0) return -1;

            int braceOpen = content.IndexOf('{', start);
            if (braceOpen < 0) return -1;

            int depth = 1;
            int i = braceOpen + 1;
            while (i < content.Length && depth > 0)
            {
                char c = content[i];
                if (c == '{') depth++;
                else if (c == '}') depth--;
                i++;
            }

            return depth == 0 ? i - 1 : -1;
        }

    }
}
