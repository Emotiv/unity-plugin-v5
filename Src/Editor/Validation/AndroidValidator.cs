using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace Emotiv.Cortex.Editor.Validation
{
    public class AndroidValidator : IValidator
    {
        private const string ManifestRelativePath = "Plugins/Android/AndroidManifest.xml";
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

        public string SectionTitle => "Android Validation";
        public PlatformStatus Status { get; private set; } = PlatformStatus.SetupRequired;
        public IReadOnlyList<ValidationItem> Items => _items;

        public bool HasFixes =>
            _manifestExists &&
            !string.IsNullOrWhiteSpace(_getClientId?.Invoke()) &&
            (!_items[1].IsPassed || !_items[2].IsPassed);

        public AndroidValidator(Func<string> getClientId)
        {
            _getClientId = getClientId;

            _items = new List<ValidationItem>
            {
                // 0: manifest file exists
                new ValidationItem(
                    "AndroidManifest.xml configured",
                    "Custom Main Manifest is not enabled. In Unity, go to Edit \u2192 Project Settings \u2192 Player \u2192 Android \u2192 Publishing Settings and enable 'Custom Main Manifest'."),

                // 1: all required permissions
                new ValidationItem(
                    "Required permissions configured",
                    "One or more required permissions are missing from AndroidManifest.xml."),

                // 2: UniWebView activity with deeplink
                new ValidationItem(
                    "UniWebView Activity configured",
                    "UniWebViewAuthenticationActivity is missing or misconfigured in AndroidManifest.xml. Required for OAuth deeplink login.")
            };
        }

        public void Validate()
        {
            string manifestPath = GetManifestPath();

            _manifestExists = File.Exists(manifestPath);
            _items[0].IsPassed = _manifestExists;

            if (_manifestExists)
            {
                string content = File.ReadAllText(manifestPath);

                var missing = GetMissingPermissions(content);
                _items[1].IsPassed = missing.Count == 0;
                _items[1].FailDescription = missing.Count > 0
                    ? "Missing permissions:\n\u2022 " + string.Join("\n\u2022 ", missing)
                    : "One or more required permissions are missing from AndroidManifest.xml.";

                bool activityPresent = content.Contains(UniWebViewActivityName)
                                      && content.Contains("android:host=\"authorize\"");

                string clientId = _getClientId?.Invoke() ?? "";
                string expectedScheme = string.IsNullOrWhiteSpace(clientId) ? null : ComputeScheme();
                bool schemeMatches = expectedScheme == null
                                     || content.Contains($"android:scheme=\"{expectedScheme}\"");

                _items[2].IsPassed = activityPresent && schemeMatches;

                if (!_items[2].IsPassed)
                {
                    if (activityPresent && !schemeMatches)
                        _items[2].FailDescription =
                            "UniWebViewAuthenticationActivity OAuth scheme is outdated. Run Fix All to update it to match the current Client ID.";
                    else
                        _items[2].FailDescription =
                            "UniWebViewAuthenticationActivity is missing or misconfigured in AndroidManifest.xml. Required for OAuth deeplink login.";
                }
                
            }
            else
            {
                _items[1].IsPassed = false;
                _items[2].IsPassed = false;
                _items[2].FailDescription = "AndroidManifest.xml is missing; enable 'Custom Main Manifest' to validate permissions.";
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

            AssetDatabase.Refresh();
            Validate();
        }

        // ---- Private helpers ----

        private static string GetManifestPath() =>
            Path.Combine(Application.dataPath, ManifestRelativePath);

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

            string scheme = ComputeScheme();

            // Add or update UniWebView activity
            string activityXPath = $"activity[@android:name='{UniWebViewActivityName}']";
            XmlElement existingActivity = (XmlElement)appEl.SelectSingleNode(activityXPath, nsMgr);
            if (existingActivity == null)
            {
                AddUniWebViewActivity(doc, appEl, scheme);
            }
            else
            {
                XmlElement dataEl = (XmlElement)existingActivity.SelectSingleNode(
                    "intent-filter/data[@android:host='authorize']", nsMgr);
                if (dataEl != null)
                    dataEl.SetAttribute("scheme", AndroidNs, scheme);
                else
                    existingActivity.AppendChild(BuildOAuthIntentFilter(doc, scheme));
            }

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

        private static void AddUniWebViewActivity(XmlDocument doc, XmlElement appEl, string scheme)
        {
            XmlElement activity = doc.CreateElement("activity");
            activity.SetAttribute("name", AndroidNs, UniWebViewActivityName);
            activity.SetAttribute("exported", AndroidNs, "true");
            activity.SetAttribute("launchMode", AndroidNs, "singleTask");
            activity.AppendChild(BuildOAuthIntentFilter(doc, scheme));
            appEl.AppendChild(activity);
        }

        private static XmlElement BuildOAuthIntentFilter(XmlDocument doc, string scheme)
        {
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
            data.SetAttribute("scheme", AndroidNs, scheme);
            data.SetAttribute("host", AndroidNs, "authorize");
            filter.AppendChild(data);

            return filter;
        }

        private string ComputeScheme()
        {
            string clientId = _getClientId?.Invoke() ?? "";
            if (string.IsNullOrWhiteSpace(clientId))
                throw new InvalidOperationException(
                    "Client ID is not configured. Set the Client ID in the Emotiv Cortex SDK Settings window before applying fixes.");

            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(clientId));
                var sb = new StringBuilder(32);
                foreach (byte b in hash)
                    sb.Append(b.ToString("x2"));
                return "emotiv-" + sb.ToString();
            }
        }

    }
}
