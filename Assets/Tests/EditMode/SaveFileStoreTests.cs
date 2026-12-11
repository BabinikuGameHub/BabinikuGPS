using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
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
            File.WriteAllText(_path, "v8");
            SaveLoadResult<Save> result = SaveFileStore.LoadWithRecovery(_path, Parse, s => s.Version, currentVersion: 7);
            Assert.AreEqual(SaveLoadStatus.NewerVersionDetected, result.Status);
            Assert.AreEqual(8, result.DetectedVersion);
            Assert.AreEqual("v8", File.ReadAllText(_path));
            Assert.IsNull(result.QuarantinedPath);
        }

        [Test]
        public void PlayerData_V6MigratesToFreshV7Progress()
        {
            Type playerDataType = RuntimeType("PlayerData");
            object data = Activator.CreateInstance(playerDataType);
            SetField(playerDataType, data, "version", 6);
            SetField(playerDataType, data, "points", 900000L);
            SetField(playerDataType, data, "pityCounter", 31);
            SetField(playerDataType, data, "freeGuidedPullUsed", true);
            SetField(playerDataType, data, "fanTokens", 17);
            DateTime oldCreationDay = new DateTime(2020, 1, 1, 4, 0, 0);
            SetField(playerDataType, data, "creationResetDay", oldCreationDay);
            foreach (string name in new[] { "characters", "poiData", "territories" })
                SetField(playerDataType, data, name, NewWithOneEntry(playerDataType.GetField(name).FieldType));

            playerDataType.GetMethod("MigrateIfNeeded").Invoke(data, null);

            Assert.AreEqual(7, GetField(playerDataType, data, "version"));
            Assert.AreEqual(10000L, GetField(playerDataType, data, "points"));
            Assert.AreEqual(0, GetField(playerDataType, data, "pityCounter"));
            Assert.AreEqual(false, GetField(playerDataType, data, "freeGuidedPullUsed"));
            Assert.AreEqual(0, GetField(playerDataType, data, "fanTokens"));
            foreach (string name in new[] { "characters", "poiData", "territories" })
                Assert.AreEqual(0, ((ICollection)GetField(playerDataType, data, name)).Count, name);
            Assert.AreEqual(DailyResetSchedule.GetLatestResetBoundary(DateTime.Now),
                GetField(playerDataType, data, "creationResetDay"));
        }

        [Test]
        public void PlayerData_V7EconomyFieldsRoundTripThroughJson()
        {
            Type playerDataType = RuntimeType("PlayerData");
            object data = Activator.CreateInstance(playerDataType);
            DateTime creationDay = new DateTime(2026, 12, 4, 4, 0, 0);
            SetField(playerDataType, data, "version", 7);
            SetField(playerDataType, data, "pityCounter", 23);
            SetField(playerDataType, data, "creationResetDay", creationDay);
            SetField(playerDataType, data, "freeGuidedPullUsed", true);
            SetField(playerDataType, data, "fanTokens", 9);

            Type jsonConvert = Type.GetType("Mapbox.Json.JsonConvert, Mapbox.Json");
            Assert.IsNotNull(jsonConvert, "PlayerData is saved with Mapbox.Json.");
            MethodInfo serialize = jsonConvert.GetMethods().Single(m => m.Name == "SerializeObject" && m.GetParameters().Length == 1);
            MethodInfo deserialize = jsonConvert.GetMethod("DeserializeObject", new[] { typeof(string), typeof(Type) });
            string json = (string)serialize.Invoke(null, new[] { data });
            object restored = deserialize.Invoke(null, new object[] { json, playerDataType });

            Assert.AreEqual(23, GetField(playerDataType, restored, "pityCounter"));
            Assert.AreEqual(creationDay, GetField(playerDataType, restored, "creationResetDay"));
            Assert.AreEqual(true, GetField(playerDataType, restored, "freeGuidedPullUsed"));
            Assert.AreEqual(9, GetField(playerDataType, restored, "fanTokens"));
        }

        private static object NewWithOneEntry(Type type)
        {
            object collection = Activator.CreateInstance(type);
            Type[] args = type.GetGenericArguments();
            if (collection is IDictionary dictionary)
                dictionary.Add("old", 1);
            else
                ((IList)collection).Add(Activator.CreateInstance(args[0]));
            return collection;
        }

        private static Type RuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, "Runtime type not loaded: " + typeName);
            return type;
        }

        private static void SetField(Type type, object target, string field, object value)
            => type.GetField(field).SetValue(target, value);

        private static object GetField(Type type, object target, string field)
            => type.GetField(field).GetValue(target);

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
            if (text == "v8") return new Save { Version = 8, Value = text };
            if (text == "backup") return new Save { Version = 6, Value = text };
            return new Save { Version = 6, Value = text };
        }
    }
}
