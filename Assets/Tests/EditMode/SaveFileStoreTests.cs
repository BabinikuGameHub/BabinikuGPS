using System;
using System.IO;
using System.Linq;
using System.Text;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    public class SaveFileStoreTests
    {
        private string _directory;
        private string _path;

        private sealed class Save
        {
            public int Version;
            public string Value;
        }

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "BabinikuGPS.SaveFileStoreTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, "save.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void WriteAtomic_WritesUtf8WithoutBomAndRotatesPreviousMain()
        {
            SaveFileStore.WriteAtomic(_path, "first");
            Assert.AreEqual("first", File.ReadAllText(_path, Encoding.UTF8));
            SaveFileStore.WriteAtomic(_path, "second");
            Assert.AreEqual("second", File.ReadAllText(_path, Encoding.UTF8));
            Assert.AreEqual("first", File.ReadAllText(SaveFileStore.GetBackupPath(_path), Encoding.UTF8));
            CollectionAssert.AreNotEqual(Encoding.UTF8.GetPreamble(), File.ReadAllBytes(_path).Take(3));
            Assert.IsFalse(File.Exists(SaveFileStore.GetTempPath(_path)));
        }

        [Test]
        public void LoadWithRecovery_ReturnsMainWhenItParses()
        {
            File.WriteAllText(_path, "main");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version);
            Assert.AreEqual(SaveLoadStatus.Ok, result.Status);
            Assert.AreEqual("main", result.Data.Value);
        }

        [Test]
        public void CurrentVersion_IsSevenAndLoadsV6ForFreshStartHandling()
        {
            Assert.AreEqual(7, SaveFileStore.CurrentSaveVersion);
            File.WriteAllText(_path, "legacy");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version);
            Assert.AreEqual(SaveLoadStatus.Ok, result.Status);
            Assert.AreEqual(6, result.DetectedVersion);
        }

        [Test]
        public void LoadWithRecovery_LoadsMainThenBackupAndQuarantinesCorruptMain()
        {
            File.WriteAllText(_path, "broken");
            File.WriteAllText(SaveFileStore.GetBackupPath(_path), "backup");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, utcNow: new DateTime(2026, 11, 30, 1, 2, 3, DateTimeKind.Utc));
            Assert.AreEqual(SaveLoadStatus.RecoveredFromBackup, result.Status);
            Assert.AreEqual("backup", result.Data.Value);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
            Assert.AreEqual("broken", File.ReadAllText(result.QuarantinedPath));
        }

        [Test]
        public void LoadWithRecovery_QuarantinesCorruptMainWithoutBackup()
        {
            File.WriteAllText(_path, "broken");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, utcNow: DateTime.UtcNow);
            Assert.AreEqual(SaveLoadStatus.QuarantinedCorrupt, result.Status);
            Assert.IsNull(result.Data);
            Assert.IsTrue(File.Exists(result.QuarantinedPath));
        }

        [Test]
        public void LoadWithRecovery_ReportsMissingFile()
        {
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version);
            Assert.AreEqual(SaveLoadStatus.NotFound, result.Status);
        }

        [Test]
        public void LoadWithRecovery_DoesNotQuarantineOrModifyNewerVersion()
        {
            File.WriteAllText(_path, "v7");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, currentVersion: 6);
            Assert.AreEqual(SaveLoadStatus.NewerVersionDetected, result.Status);
            Assert.AreEqual(7, result.DetectedVersion);
            Assert.AreEqual("v7", File.ReadAllText(_path));
            Assert.IsNull(result.QuarantinedPath);
        }

        [Test]
        public void LoadWithRecovery_PrefersValidMainOverNewerBackup_AndChecksBackupWhenMainCorrupt()
        {
            File.WriteAllText(_path, "main");
            File.WriteAllText(SaveFileStore.GetBackupPath(_path), "v7");

            SaveLoadResult<Save> validMainResult = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, currentVersion: 6);
            Assert.AreEqual(SaveLoadStatus.Ok, validMainResult.Status);
            Assert.AreEqual("main", validMainResult.Data.Value);
            Assert.IsNull(validMainResult.QuarantinedPath);

            File.WriteAllText(_path, "broken");
            SaveLoadResult<Save> corruptMainResult = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, currentVersion: 6);
            Assert.AreEqual(SaveLoadStatus.NewerVersionDetected, corruptMainResult.Status);
            Assert.AreEqual(7, corruptMainResult.DetectedVersion);
            Assert.IsNull(corruptMainResult.QuarantinedPath);
            Assert.AreEqual("broken", File.ReadAllText(_path));
        }

        [Test]
        public void WriteAtomic_ConsecutiveWritesOverwriteBackupAndLeaveNoTemp()
        {
            SaveFileStore.WriteAtomic(_path, "first");
            SaveFileStore.WriteAtomic(_path, "second");
            SaveFileStore.WriteAtomic(_path, "third");

            Assert.AreEqual("third", File.ReadAllText(_path, Encoding.UTF8));
            Assert.AreEqual("second", File.ReadAllText(SaveFileStore.GetBackupPath(_path), Encoding.UTF8));
            Assert.IsFalse(File.Exists(SaveFileStore.GetTempPath(_path)));
        }

        private static Save Parse(string text)
        {
            if (text == "broken") throw new FormatException("bad save");
            if (text == "v7") return new Save { Version = 7, Value = text };
            if (text == "backup") return new Save { Version = 6, Value = text };
            return new Save { Version = 6, Value = text };
        }
    }
}
