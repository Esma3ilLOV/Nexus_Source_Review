using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace APlagueTaleArabicInstaller
{
    public class PackageFileSpec
    {
        public string RelativePath { get; set; }
        public string ResourceName { get; set; }
        public string ExpectedSha256 { get; set; }
    }

    public class GameFolderStatus
    {
        public bool IsValidGameFolder { get; set; }
        public string Summary { get; set; }
        public bool HasBackup { get; set; }
        public bool IsAlreadyLocalized { get; set; }
    }

    public static class InstallerEngine
    {
        public static readonly string[] RequiredRelPaths = new[]
        {
            "All.psc",
            @"FONT\ENGLISH.DPC",
            @"TRTEXT\tt01.pc"
        };

        private static readonly Dictionary<string, string> ResourceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "All.psc", "All.psc" },
            { @"FONT\ENGLISH.DPC", "ENGLISH.DPC" },
            { @"TRTEXT\tt01.pc", "tt01.pc" }
        };

        public static string ComputeFileSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
            }
        }

        public static string ComputeStreamSha256(Stream stream)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
            }
        }

        private static Stream OpenEmbeddedResource(string resourceName)
        {
            var asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream(resourceName);
            if (s != null) return s;

            foreach (string name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith("." + resourceName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, resourceName, StringComparison.OrdinalIgnoreCase))
                {
                    return asm.GetManifestResourceStream(name);
                }
            }
            throw new FileNotFoundException("تعذر العثور على المورد المدمج داخل برنامج التثبيت: " + resourceName);
        }

        public static Dictionary<string, string> LoadExpectedChecksums()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string text;
            using (var s = OpenEmbeddedResource("SHA256SUMS.txt"))
            using (var reader = new StreamReader(s, Encoding.UTF8))
            {
                text = reader.ReadToEnd();
            }

            foreach (string rawLine in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim().TrimStart('\uFEFF');
                int starIdx = line.IndexOf('*');
                if (starIdx > 0)
                {
                    string hash = line.Substring(0, starIdx).Trim().ToUpperInvariant();
                    string rel = line.Substring(starIdx + 1).Trim();
                    map[rel] = hash;
                }
            }
            return map;
        }

        public static bool VerifyEmbeddedPackage(Action<string> log, out Dictionary<string, string> expectedHashes)
        {
            expectedHashes = LoadExpectedChecksums();
            foreach (string rel in RequiredRelPaths)
            {
                if (!expectedHashes.ContainsKey(rel))
                {
                    log("خطأ: البصمة المرجعية غير موجودة في SHA256SUMS.txt للملف: " + rel);
                    return false;
                }
                string expected = expectedHashes[rel];
                string resName = ResourceMap[rel];
                using (var s = OpenEmbeddedResource(resName))
                {
                    string actual = ComputeStreamSha256(s);
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        log(string.Format("فشل التحقق من سلامة الحزمة للملف {0}: المتوقع {1}، الفعلي {2}", rel, expected, actual));
                        return false;
                    }
                    log("تم التحقق من سلامة ملف الحزمة: " + rel + " (" + actual.Substring(0, 12) + "...)");
                }
            }
            return true;
        }

        public static string DetectGameFolder()
        {
            var candidates = new List<string>
            {
                @"D:\APlagueTale",
                @"C:\Program Files (x86)\Steam\steamapps\common\A Plague Tale Innocence",
                @"D:\SteamLibrary\steamapps\common\A Plague Tale Innocence",
                @"E:\SteamLibrary\steamapps\common\A Plague Tale Innocence",
                @"C:\Program Files\Epic Games\APlagueTaleInnocence",
                @"D:\Games\A Plague Tale Innocence",
                @"D:\Games\APlagueTale"
            };

            foreach (string dir in candidates)
            {
                if (InspectGameFolder(dir).IsValidGameFolder)
                    return dir;
            }
            return "";
        }

        public static GameFolderStatus InspectGameFolder(string gameDir)
        {
            var status = new GameFolderStatus();
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
            {
                status.Summary = "المجلد المحدد غير موجود.";
                return status;
            }

            string exePath = Path.Combine(gameDir, "APlagueTaleInnocence_x64.exe");
            bool hasExe = File.Exists(exePath);
            bool hasAll = File.Exists(Path.Combine(gameDir, "All.psc"));
            bool hasFont = File.Exists(Path.Combine(gameDir, @"FONT\ENGLISH.DPC"));
            bool hasText = File.Exists(Path.Combine(gameDir, @"TRTEXT\tt01.pc"));

            if (!hasExe || !hasAll || !hasFont || !hasText)
            {
                var missing = new List<string>();
                if (!hasExe) missing.Add("APlagueTaleInnocence_x64.exe");
                if (!hasAll) missing.Add("All.psc");
                if (!hasFont) missing.Add(@"FONT\ENGLISH.DPC");
                if (!hasText) missing.Add(@"TRTEXT\tt01.pc");
                status.IsValidGameFolder = false;
                status.Summary = "هذا المجلد لا يبدو مجلد اللعبة الصحيح. الملفات الناقصة: " + string.Join("، ", missing);
                return status;
            }

            status.IsValidGameFolder = true;
            string bakDir = Path.Combine(gameDir, "_ArabicPatchBackup");
            status.HasBackup =
                File.Exists(Path.Combine(bakDir, "All.psc")) &&
                File.Exists(Path.Combine(bakDir, @"FONT\ENGLISH.DPC")) &&
                File.Exists(Path.Combine(bakDir, @"TRTEXT\tt01.pc"));

            try
            {
                var hashes = LoadExpectedChecksums();
                string curTt = ComputeFileSha256(Path.Combine(gameDir, @"TRTEXT\tt01.pc"));
                string curAll = ComputeFileSha256(Path.Combine(gameDir, "All.psc"));
                string curFont = ComputeFileSha256(Path.Combine(gameDir, @"FONT\ENGLISH.DPC"));
                status.IsAlreadyLocalized =
                    string.Equals(curTt, hashes[@"TRTEXT\tt01.pc"], StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(curAll, hashes["All.psc"], StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(curFont, hashes[@"FONT\ENGLISH.DPC"], StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                status.IsAlreadyLocalized = false;
            }

            if (status.IsAlreadyLocalized)
                status.Summary = "مجلد اللعبة صحيح — التعريب النهائي مثبّت حاليًا" + (status.HasBackup ? " (النسخة الاحتياطية متوفرة)." : ".");
            else
                status.Summary = "مجلد اللعبة صحيح وجاهز لتثبيت التعريب" + (status.HasBackup ? " (توجد نسخة احتياطية سابقة)." : ".");

            return status;
        }

        public static bool IsGameRunning(string gameDir, out string details)
        {
            details = "";
            try
            {
                foreach (var proc in Process.GetProcessesByName("APlagueTaleInnocence_x64"))
                {
                    details = "تم رصد تشغيل اللعبة حاليًا (APlagueTaleInnocence_x64.exe، PID=" + proc.Id + ").";
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(gameDir))
                {
                    string norm = Path.GetFullPath(gameDir).TrimEnd('\\') + "\\";
                    foreach (var proc in Process.GetProcesses())
                    {
                        try
                        {
                            string fn = proc.MainModule != null ? proc.MainModule.FileName : null;
                            if (!string.IsNullOrEmpty(fn) && fn.StartsWith(norm, StringComparison.OrdinalIgnoreCase))
                            {
                                details = "تعمل عملية من داخل مجلد اللعبة حاليًا: " + Path.GetFileName(fn);
                                return true;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool HasWriteAccess(string gameDir)
        {
            try
            {
                string testFile = Path.Combine(gameDir, ".apt_write_test_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                File.WriteAllText(testFile, "test");
                File.Delete(testFile);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static bool InstallLocalization(string gameDir, Action<int> setProgress, Action<string> log, out string errorMsg)
        {
            errorMsg = "";
            try
            {
                setProgress(5);
                var status = InspectGameFolder(gameDir);
                if (!status.IsValidGameFolder)
                {
                    errorMsg = status.Summary;
                    return false;
                }

                string runningInfo;
                if (IsGameRunning(gameDir, out runningInfo))
                {
                    errorMsg = runningInfo + "\nيرجى إغلاق اللعبة تمامًا ثم إعادة المحاولة.";
                    return false;
                }

                setProgress(15);
                log("جارٍ التحقق من سلامة ملفات حزمة التعريب وبصمات SHA-256...");
                Dictionary<string, string> expectedHashes;
                if (!VerifyEmbeddedPackage(log, out expectedHashes))
                {
                    errorMsg = "فشل التحقق من سلامة ملفات التعريب المدمجة.";
                    return false;
                }

                setProgress(30);
                string bakDir = Path.Combine(gameDir, "_ArabicPatchBackup");
                Directory.CreateDirectory(bakDir);
                string bakManifestPath = Path.Combine(bakDir, "BACKUP_SHA256.txt");
                var bakHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                bool allBackupsAlreadyExist =
                    File.Exists(Path.Combine(bakDir, "All.psc")) &&
                    File.Exists(Path.Combine(bakDir, @"FONT\ENGLISH.DPC")) &&
                    File.Exists(Path.Combine(bakDir, @"TRTEXT\tt01.pc"));

                if (allBackupsAlreadyExist)
                {
                    log("توجد نسخة احتياطية أصلية مسبقة في _ArabicPatchBackup — سيتم الحفاظ عليها دون استبدالها.");
                    foreach (string rel in RequiredRelPaths)
                    {
                        bakHashes[rel] = ComputeFileSha256(Path.Combine(bakDir, rel));
                    }
                    if (!File.Exists(bakManifestPath))
                    {
                        var lines = new List<string>();
                        foreach (var kv in bakHashes)
                            lines.Add(kv.Value + " *" + kv.Key);
                        File.WriteAllLines(bakManifestPath, lines, Encoding.UTF8);
                    }
                }
                else
                {
                    log("جارٍ إنشاء نسخة احتياطية للملفات الأصلية داخل _ArabicPatchBackup...");
                    var manifestLines = new List<string>();
                    foreach (string rel in RequiredRelPaths)
                    {
                        string src = Path.Combine(gameDir, rel);
                        string dstBak = Path.Combine(bakDir, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dstBak));
                        if (!File.Exists(dstBak))
                        {
                            File.Copy(src, dstBak, false);
                        }
                        string h = ComputeFileSha256(dstBak);
                        bakHashes[rel] = h;
                        manifestLines.Add(h + " *" + rel);
                        log("تم حفظ نسخة احتياطية: " + rel + " (" + h.Substring(0, 12) + "...)");
                    }
                    File.WriteAllLines(bakManifestPath, manifestLines, Encoding.UTF8);
                }

                setProgress(55);
                log("جارٍ نسخ ملفات التعريب إلى مجلد اللعبة...");
                int step = 55;
                foreach (string rel in RequiredRelPaths)
                {
                    string dst = Path.Combine(gameDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    string tempDst = dst + ".tmp_apt";
                    using (var resStream = OpenEmbeddedResource(ResourceMap[rel]))
                    using (var outStream = File.Create(tempDst))
                    {
                        resStream.CopyTo(outStream);
                    }
                    File.Copy(tempDst, dst, true);
                    File.Delete(tempDst);
                    step += 10;
                    setProgress(step);
                    log("تم نسخ: " + rel);
                }

                setProgress(90);
                log("جارٍ التحقق النهائي من بصمات SHA-256 للملفات المثبّتة...");
                foreach (string rel in RequiredRelPaths)
                {
                    string dst = Path.Combine(gameDir, rel);
                    string actual = ComputeFileSha256(dst);
                    string expected = expectedHashes[rel];
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        log("تحذير: فشل تطابق SHA-256 للملف " + rel + " بعد النسخ! جارٍ استرجاع النسخة الاحتياطية...");
                        foreach (string r2 in RequiredRelPaths)
                        {
                            string b2 = Path.Combine(bakDir, r2);
                            if (File.Exists(b2)) File.Copy(b2, Path.Combine(gameDir, r2), true);
                        }
                        errorMsg = "فشل التحقق من بصمة الملف المثبّت " + rel + ". تم استرجاع النسخة الاحتياطية تلقائيًا.";
                        return false;
                    }
                    log("تطابق SHA-256 مؤكد: " + rel + " (" + actual.Substring(0, 12) + "...)");
                }

                setProgress(100);
                log("اكتمل تثبيت التعريب بنجاح تام!");
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = "حدث خطأ أثناء التثبيت: " + ex.Message;
                log(errorMsg);
                return false;
            }
        }

        public static bool RestoreBackup(string gameDir, Action<int> setProgress, Action<string> log, out string errorMsg)
        {
            errorMsg = "";
            try
            {
                setProgress(5);
                var status = InspectGameFolder(gameDir);
                if (!status.IsValidGameFolder)
                {
                    errorMsg = status.Summary;
                    return false;
                }

                string runningInfo;
                if (IsGameRunning(gameDir, out runningInfo))
                {
                    errorMsg = runningInfo + "\nيرجى إغلاق اللعبة تمامًا قبل استعادة الملفات الأصلية.";
                    return false;
                }

                string bakDir = Path.Combine(gameDir, "_ArabicPatchBackup");
                if (!status.HasBackup)
                {
                    errorMsg = "تعذر العثور على مجلد النسخة الاحتياطية _ArabicPatchBackup أو أن بعض ملفاته مفقودة داخل مجلد اللعبة.";
                    return false;
                }

                setProgress(25);
                var expectedBakHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string bakManifestPath = Path.Combine(bakDir, "BACKUP_SHA256.txt");
                if (File.Exists(bakManifestPath))
                {
                    foreach (string rawLine in File.ReadAllLines(bakManifestPath, Encoding.UTF8))
                    {
                        string line = rawLine.Trim().TrimStart('\uFEFF');
                        int starIdx = line.IndexOf('*');
                        if (starIdx > 0)
                        {
                            expectedBakHashes[line.Substring(starIdx + 1).Trim()] = line.Substring(0, starIdx).Trim().ToUpperInvariant();
                        }
                    }
                }

                foreach (string rel in RequiredRelPaths)
                {
                    string srcBak = Path.Combine(bakDir, rel);
                    string bakHash = ComputeFileSha256(srcBak);
                    if (expectedBakHashes.ContainsKey(rel) &&
                        !string.Equals(bakHash, expectedBakHashes[rel], StringComparison.OrdinalIgnoreCase))
                    {
                        errorMsg = "تغيّرت بصمة ملف النسخة الاحتياطية " + rel + "؛ تم إيقاف الاستعادة حفاظًا على سلامة اللعبة.";
                        return false;
                    }
                    expectedBakHashes[rel] = bakHash;
                }

                setProgress(50);
                log("جارٍ استعادة الملفات الأصلية من _ArabicPatchBackup (مع الإبقاء على النسخة الاحتياطية محفوظة)...");
                int step = 50;
                foreach (string rel in RequiredRelPaths)
                {
                    string srcBak = Path.Combine(bakDir, rel);
                    string dst = Path.Combine(gameDir, rel);
                    File.Copy(srcBak, dst, true);
                    step += 12;
                    setProgress(step);
                    log("تمت استعادة: " + rel);
                }

                setProgress(90);
                log("جارٍ التحقق من بصمات SHA-256 بعد الاستعادة...");
                foreach (string rel in RequiredRelPaths)
                {
                    string actual = ComputeFileSha256(Path.Combine(gameDir, rel));
                    string expected = expectedBakHashes[rel];
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        errorMsg = "فشل تطابق SHA-256 بعد استعادة الملف: " + rel;
                        return false;
                    }
                    log("تطابق الاستعادة مؤكد: " + rel + " (" + actual.Substring(0, 12) + "...)");
                }

                setProgress(100);
                log("تمت استعادة الملفات الأصلية وإزالة التعريب بنجاح!");
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = "حدث خطأ أثناء الاستعادة: " + ex.Message;
                log(errorMsg);
                return false;
            }
        }
    }
}
