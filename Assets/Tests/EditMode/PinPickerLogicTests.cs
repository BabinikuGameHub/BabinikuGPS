using System.Collections.Generic;
using BabinikuGPS.Core;
using NUnit.Framework;

namespace BabinikuGPS.Tests.EditMode
{
    [TestFixture]
    public class PinPickerLogicTests
    {
        [Test]
        public void BuildSortedOwnedList_FiltersUnownedAndPlacesDeployedAtBottom()
        {
            List<PinPickerEntry> entries = new List<PinPickerEntry>
            {
                new PinPickerEntry("unowned", "Unowned", 3, 0, 0),
                new PinPickerEntry("busy", "Kumir", 2, 1, 1),
                new PinPickerEntry("lv1", "Ahab", 1, 2, 0),
                new PinPickerEntry("lv3", "Saruko", 3, 1, 0),
                new PinPickerEntry("lv2b", "Lemomi", 2, 3, 1),
                new PinPickerEntry("lv2a", "Daming", 2, 1, 0)
            };

            List<PinPickerEntry> sorted = PinPickerLogic.BuildSortedOwnedList(entries);

            Assert.AreEqual(5, sorted.Count);
            Assert.AreEqual("Saruko", sorted[0].Name);   // Available, Lv3
            Assert.AreEqual("Daming", sorted[1].Name);   // Available, Lv2, 'D'
            Assert.AreEqual("Ahab", sorted[2].Name);     // Available, Lv1
            Assert.AreEqual("Kumir", sorted[3].Name);    // Deployed family out
            Assert.AreEqual("Lemomi", sorted[4].Name);   // Deployed family out
            Assert.AreEqual(0, sorted[3].AvailableCount);
            Assert.AreEqual(0, sorted[4].AvailableCount);
        }

        [Test]
        public void AvailableCount_ClampsAtZeroWhenDeployedExceedsOwned()
        {
            PinPickerEntry entry = new PinPickerEntry("id", "Test", 1, 1, 3);
            Assert.AreEqual(0, entry.AvailableCount);
        }

        [Test]
        public void IsSameBaseName_RecognizesLevelVariants()
        {
            Assert.IsTrue(PinPickerLogic.IsSameBaseName("Saruko Lv1", "Saruko Lv3"));
            Assert.IsFalse(PinPickerLogic.IsSameBaseName("Saruko", "Kumir"));
        }

        [Test]
        public void BuildSortedOwnedList_BlocksEveryLevelOfADeployedFamily()
        {
            List<PinPickerEntry> sorted = PinPickerLogic.BuildSortedOwnedList(new[]
            {
                new PinPickerEntry("saruko1", "Saruko Lv1", 1, 1, 1),
                new PinPickerEntry("saruko2", "Saruko Lv2", 2, 1, 0),
                new PinPickerEntry("kumir1", "Kumir Lv1", 1, 1, 0)
            });

            PinPickerEntry sameFamily = sorted.Find(entry => entry.Id == "saruko2");
            Assert.AreEqual(0, sameFamily.AvailableCount);
            Assert.AreEqual(1, sorted.Find(entry => entry.Id == "kumir1").AvailableCount);
            Assert.AreEqual("Kumir Lv1", sorted[0].Name, "The only deployable family should sort first.");
        }
    }
}
