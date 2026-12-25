using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor.Tests
{
    public class CheckPoseTest
    {
        static float Muscle(float[] muscles, string name) => muscles[System.Array.IndexOf(HumanTrait.MuscleName, name)];

        [Test]
        public void Apply_NameWithoutSide_ChangesBothSides()
        {
            var rest = Enumerable.Repeat(0.25f, HumanTrait.MuscleCount).ToArray();
            var posed = new CheckPose("膝", ("Lower Leg Stretch", -1)).Apply(rest);

            Assert.That(Muscle(posed, "Left Lower Leg Stretch"), Is.EqualTo(-1));
            Assert.That(Muscle(posed, "Right Lower Leg Stretch"), Is.EqualTo(-1));
            Assert.That(posed.Count(m => m == 0.25f), Is.EqualTo(HumanTrait.MuscleCount - 2));
            Assert.That(rest, Is.All.EqualTo(0.25f));
        }

        [Test]
        public void Apply_NameWithSide_ChangesOneSide()
        {
            var posed = new CheckPose("左膝", ("Left Lower Leg Stretch", -1)).Apply(new float[HumanTrait.MuscleCount]);

            Assert.That(Muscle(posed, "Left Lower Leg Stretch"), Is.EqualTo(-1));
            Assert.That(Muscle(posed, "Right Lower Leg Stretch"), Is.EqualTo(0));
        }

        [Test]
        public void All_UsesExistingMusclesAndUniqueNames()
        {
            var names = HumanTrait.MuscleName.Concat(HumanTrait.MuscleName.Select(n => n.Replace("Left ", "").Replace("Right ", ""))).ToHashSet();

            Assert.That(CheckPose.All.SelectMany(p => p.Muscles.Keys).Where(k => !names.Contains(k)), Is.Empty);
            Assert.That(CheckPose.All.Select(p => p.Name), Is.Unique);
        }
    }
}
