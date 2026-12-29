using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SnipDog
{
    public sealed class UpdateInfo
    {
        public string TagName { get; set; }
        public string Version { get; set; }
        public string HtmlUrl { get; set; }
        public string DownloadUrl { get; set; }
        public string AssetName { get; set; }
        public long AssetSize { get; set; }
        public string ReleaseNotes { get; set; }
        public bool IsPrerelease { get; set; }
        public bool IsDraft { get; set; }
        public bool UpdateAvailable { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class GitHubUpdater
    {
        public static int CompareSemVer(string current, string latest)
        {
            int[] a, b;
            bool aPre, bPre;
            if (!TryParseSemVer(current, out a, out aPre) || !TryParseSemVer(latest, out b, out bPre))
                return 0;

            for (int i = 0; i < 3; i++)
            {
                if (a[i] < b[i]) return -1;
                if (a[i] > b[i]) return 1;
            }
            if (aPre && !bPre) return -1;
            if (!aPre && bPre) return 1;
            return 0;
        }

        public static bool TryParseSemVer(string raw, out int[] parts, out bool isPrerelease)
        {
            parts = new[] { 0, 0, 0 };
            isPrerelease = false;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);

            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                isPrerelease = true;
                s = s.Substring(0, dash);
            }
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);

            var tokens = s.Split('.');
            if (tokens.Length < 2 || tokens.Length > 4) return false;

            for (int i = 0; i < 3; i++)
            {
                if (i < tokens.Length)
                {
                    int n;
                    if (!int.TryParse(tokens[i], out n) || n < 0) return false;
                    parts[i] = n;
                }
            }
            return true;
        }

        public static UpdateInfo ParseReleaseJson(string json)
        {
            var info = new UpdateInfo();
            if (string.IsNullOrWhiteSpace(json))
            {
                info.ErrorMessage = "Empty response from GitHub.";
                return info;
            }

            try
            {
                var ser = new JavaScriptSerializer();
                var root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null)
                {
                    info.ErrorMessage = "Invalid JSON from GitHub.";
                    return info;
                }

                info.TagName = GetString(root, "tag_name");
                info.Version = info.TagName.TrimStart('v', 'V');
                info.HtmlUrl = GetString(root, "html_url");
                info.ReleaseNotes = GetString(root, "body");
                info.IsDraft = GetBool(root, "draft");
                info.IsPrerelease = GetBool(root, "prerelease");

                object assetsObj;
                if (root.TryGetValue("assets", out assetsObj) && assetsObj is System.Collections.IEnumerable && !(assetsObj is string))
                {
                    var assets = (System.Collections.IEnumerable)assetsObj;
                    string exeUrl = null, exeName = null;
                    long exeSize = 0;
                    string zipUrl = null, zipName = null;
                    long zipSize = 0;

                    foreach (var item in assets)
                    {
                        var asset = item as Dictionary<string, object>;
                        if (asset == null) continue;
                        string name = GetString(asset, "name");
                        string url = GetString(asset, "browser_download_url");
                        long size = GetLong(asset, "size");
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;

                        string lower = name.ToLowerInvariant();
                        if (lower == "snipdog.exe" || (lower.StartsWith("snipdog") && lower.EndsWith(".exe")))
                        {
                            exeUrl = url;
                            exeName = name;
                            exeSize = size;
                        }
                        else if (lower.StartsWith("snipdog") && lower.EndsWith(".zip") && zipUrl == null)
                        {
                            zipUrl = url;
                            zipName = name;
                            zipSize = size;
                        }
                    }

                    if (exeUrl != null)
                    {
                        info.DownloadUrl = exeUrl;
                        info.AssetName = exeName;
                        info.AssetSize = exeSize;
                    }
                    else if (zipUrl != null)
                    {
                        info.DownloadUrl = zipUrl;
                        info.AssetName = zipName;
                        info.AssetSize = zipSize;
                    }
                }
            }
            catch (Exception ex)
            {
                info.ErrorMessage = "Failed to parse release metadata: " + ex.Message;
            }
            return info;
        }

        public static async Task<UpdateInfo> CheckForUpdateAsync(
            string repo,
            string currentVersion,
            Func<string, Task<string>> httpGetOverride = null)
        {
            if (string.IsNullOrWhiteSpace(repo) || !repo.Contains("/"))
            {
                return new UpdateInfo { ErrorMessage = "Invalid GitHub repo format. Expected owner/repo." };
            }

            string url = string.Format("https://api.github.com/repos/{0}/releases/latest", repo.Trim().Trim('/'));
            string json;
            try
            {
                if (httpGetOverride != null)
                {
                    json = await httpGetOverride(url);
                }
                else
                {
                    EnsureTls12();
                    using (var wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "SnipDog/" + currentVersion);
                        wc.Headers.Add("Accept", "application/vnd.github+json");
                        json = await wc.DownloadStringTaskAsync(url);
                    }
                }
            }
            catch (WebException wex)
            {
                var resp = wex.Response as HttpWebResponse;
                if (resp != null && resp.StatusCode == HttpStatusCode.NotFound)
                {
                    return new UpdateInfo { ErrorMessage = "No public GitHub release found for " + repo + "." };
                }
                return new UpdateInfo { ErrorMessage = "Update check failed: " + wex.Message };
            }
            catch (Exception ex)
            {
                return new UpdateInfo { ErrorMessage = "Update check failed: " + ex.Message };
            }

            var info = ParseReleaseJson(json);
            if (!string.IsNullOrEmpty(info.ErrorMessage)) return info;
            if (info.IsDraft || info.IsPrerelease)
            {
                info.UpdateAvailable = false;
                return info;
            }

            info.UpdateAvailable = CompareSemVer(currentVersion, info.TagName) < 0;
            return info;
        }

        public static bool IsValidPeHeader(byte[] bytes)
        {
            return bytes != null && bytes.Length >= 64 && bytes[0] == (byte)'M' && bytes[1] == (byte)'Z';
        }

        public static bool IsValidPeFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            try
            {
                using (var fs = File.OpenRead(filePath))
                {
                    if (fs.Length < 64) return false;
                    byte[] header = new byte[64];
                    int read = fs.Read(header, 0, header.Length);
                    return read == 64 && IsValidPeHeader(header);
                }
            }
            catch
            {
                return false;
            }
        }

        public static string BuildApplyScript(int currentPid, string newExePath, string targetExePath, string backupExePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine("set PID=" + currentPid);
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find \"%PID%\" >NUL");
            sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
            sb.AppendLine("  ping -n 2 127.0.0.1 >NUL");
            sb.AppendLine("  goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine(string.Format("if exist \"{0}\" del /F /Q \"{0}\" >NUL 2>&1", backupExePath));
            sb.AppendLine(string.Format("copy /Y \"{0}\" \"{1}\" >NUL 2>&1", targetExePath, backupExePath));
            sb.AppendLine(string.Format("copy /Y \"{0}\" \"{1}\" >NUL 2>&1", newExePath, targetExePath));
            sb.AppendLine("if errorlevel 1 (");
            sb.AppendLine(string.Format("  copy /Y \"{0}\" \"{1}\" >NUL 2>&1", backupExePath, targetExePath));
            sb.AppendLine(")");
            sb.AppendLine(string.Format("start \"\" \"{0}\" --updated", targetExePath));
            sb.AppendLine("del \"%~f0\" >NUL 2>&1");
            return sb.ToString();
        }

        public static async Task<string> DownloadAndStageUpdateAsync(UpdateInfo info, string currentExePath)
        {
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl))
                throw new InvalidOperationException("Release has no downloadable SnipDog asset.");

            EnsureTls12();
            string stageDir = Path.Combine(Path.GetTempPath(), "SnipDog_update");
            if (Directory.Exists(stageDir))
            {
                try { Directory.Delete(stageDir, true); } catch { }
            }
            Directory.CreateDirectory(stageDir);

            string assetName = string.IsNullOrEmpty(info.AssetName) ? "SnipDog.exe" : info.AssetName;
            string downloadPath = Path.Combine(stageDir, assetName);

            using (var wc = new WebClient())
            {
                wc.Headers.Add("User-Agent", "SnipDog/" + AppConfig.Version);
                await wc.DownloadFileTaskAsync(info.DownloadUrl, downloadPath);
            }

            string newExePath = downloadPath;
            if (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string extractDir = Path.Combine(stageDir, "extracted");
                ZipFile.ExtractToDirectory(downloadPath, extractDir);
                string[] found = Directory.GetFiles(extractDir, "SnipDog.exe", SearchOption.AllDirectories);
                if (found.Length == 0)
                    throw new InvalidDataException("Downloaded ZIP does not contain SnipDog.exe.");
                newExePath = found[0];
            }

            if (!IsValidPeFile(newExePath))
                throw new InvalidDataException("Downloaded file is not a valid Windows executable (bad PE header).");

            string backupPath = currentExePath + ".bak";
            string scriptPath = Path.Combine(stageDir, "apply_update.cmd");
            int pid = Process.GetCurrentProcess().Id;
            string script = BuildApplyScript(pid, newExePath, currentExePath, backupPath);
            File.WriteAllText(scriptPath, script, Encoding.ASCII);
            return scriptPath;
        }

        public static void LaunchApplyScript(string scriptPath)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/C \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch { }
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return v.ToString();
            return "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is bool) return (bool)v;
            return false;
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }
    }
}
