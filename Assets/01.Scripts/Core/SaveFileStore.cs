using System;
using System.IO;
using System.Text;

namespace BabinikuGPS.Core
{
    public enum SaveLoadStatus
    {
        Ok = 0,
        RecoveredFromBackup = 1,
        QuarantinedCorrupt = 2,
        NewerVersionDetected = 3,
        NotFound = 4
    }

    public readonly struct SaveLoadResult<T> where T : class
    {
        public readonly SaveLoadStatus Status;
        public readonly T Data;
        public readonly string QuarantinedPath;
        public readonly int DetectedVersion;
        public readonly string ErrorMessage;

        public SaveLoadResult(SaveLoadStatus status, T data, string quarantinedPath, int detectedVersion, string errorMessage)
        { Status = status; Data = data; QuarantinedPath = quarantinedPath; DetectedVersion = detectedVersion; ErrorMessage = errorMessage; }
    }

    public static class SaveFileStore
    {
        public const int CurrentSaveVersion = 6;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string GetBackupPath(string filePath) => filePath + ".bak";
        public static string GetTempPath(string filePath) => filePath + ".tmp";

        public static void WriteAtomic(string filePath, string content)
        {
            if (filePath == null) throw new ArgumentNullException(nameof(filePath));
            string directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = GetTempPath(filePath);
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(stream, Utf8NoBom))
                {
                    writer.Write(content ?? string.Empty);
                    writer.Flush();
                    stream.Flush(true);
                }

                if (!File.Exists(filePath))
                {
                    File.Move(temp, filePath);
                    return;
                }

                string backup = GetBackupPath(filePath);
                try
                {
                    File.Replace(temp, filePath, backup, ignoreMetadataErrors: true);
                }
                catch (Exception ex) when (ex is PlatformNotSupportedException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    File.Copy(filePath, backup, overwrite: true);
                    File.Delete(filePath);
                    File.Move(temp, filePath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch
                {
                    // Preserve original write/replace exception if temp cleanup fails.
                }
                throw;
            }
        }

        public static SaveLoadResult<T> LoadWithRecovery<T>(string filePath, Func<string, T> deserialize,
            Func<T, int> getVersion, int currentVersion = CurrentSaveVersion, DateTime? utcNow = null) where T : class
        {
            if (filePath == null) throw new ArgumentNullException(nameof(filePath));
            if (deserialize == null) throw new ArgumentNullException(nameof(deserialize));
            if (getVersion == null) throw new ArgumentNullException(nameof(getVersion));
            string backup = GetBackupPath(filePath);
            bool mainExists = File.Exists(filePath);
            bool backupExists = File.Exists(backup);
            if (!mainExists && !backupExists) return Result<T>(SaveLoadStatus.NotFound, null, null, 0, null);

            T mainData = null, backupData = null;
            int mainVersion = 0, backupVersion = 0;
            Exception mainError = null, backupError = null;
            if (mainExists) TryRead(filePath, deserialize, getVersion, out mainData, out mainVersion, out mainError);

            if (mainData != null && mainVersion > currentVersion)
                return Result<T>(SaveLoadStatus.NewerVersionDetected, mainData, null, mainVersion, null);
            if (mainData != null)
                return Result<T>(SaveLoadStatus.Ok, mainData, null, mainVersion, null);

            if (backupExists) TryRead(backup, deserialize, getVersion, out backupData, out backupVersion, out backupError);
            if (backupData != null && backupVersion > currentVersion)
                return Result<T>(SaveLoadStatus.NewerVersionDetected, backupData, null, backupVersion, null);

            string quarantinedPath = null;
            if (mainExists && mainError != null)
            {
                DateTime now = utcNow ?? DateTime.UtcNow;
                quarantinedPath = filePath + ".corrupt-" + now.ToUniversalTime().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                if (File.Exists(quarantinedPath)) quarantinedPath += "-" + Guid.NewGuid().ToString("N");
                File.Move(filePath, quarantinedPath);
            }
            if (backupData != null)
                return Result<T>(SaveLoadStatus.RecoveredFromBackup, backupData, quarantinedPath, backupVersion,
                    mainError == null ? null : mainError.Message);
            if (mainExists || backupExists)
                return Result<T>(SaveLoadStatus.QuarantinedCorrupt, null, quarantinedPath, 0,
                    mainError != null ? mainError.Message : backupError != null ? backupError.Message : null);
            return Result<T>(SaveLoadStatus.NotFound, null, null, 0, null);
        }

        private static void TryRead<T>(string path, Func<string, T> deserialize, Func<T, int> getVersion,
            out T data, out int version, out Exception error) where T : class
        {
            data = null; version = 0; error = null;
            try
            {
                data = deserialize(File.ReadAllText(path, Encoding.UTF8));
                if (data == null) throw new InvalidDataException("Deserializer returned null.");
                version = getVersion(data);
            }
            catch (Exception ex) { data = null; error = ex; }
        }

        private static SaveLoadResult<T> Result<T>(SaveLoadStatus status, T data, string quarantinedPath, int version, string error)
            where T : class => new SaveLoadResult<T>(status, data, quarantinedPath, version, error);
    }
}
