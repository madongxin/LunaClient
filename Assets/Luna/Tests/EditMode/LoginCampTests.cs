using Luna.LoginCamp;
using Luna.Player;
using NUnit.Framework;
using UnityEngine;

namespace Luna.Tests.EditMode
{
    public sealed class LoginCampTests
    {
        [Test]
        public void CampGroundHeight_IsFlatAtClearingAndValidEverywhere()
        {
            var centerY = LoginCampEnvironment.SampleLocalGroundY(0f, 0f);
            var fireY = LoginCampEnvironment.SampleLocalGroundY(0.35f, 0.25f);
            var maleY = LoginCampEnvironment.SampleLocalGroundY(-1.45f, 1.38f);
            var femaleY = LoginCampEnvironment.SampleLocalGroundY(1.75f, -0.58f);
            var archerY = LoginCampEnvironment.SampleLocalGroundY(-2.45f, -1.05f);

            Assert.That(Mathf.Abs(centerY), Is.LessThan(0.05f));
            Assert.That(Mathf.Abs(fireY - centerY), Is.LessThan(0.08f));
            Assert.That(Mathf.Abs(maleY - centerY), Is.LessThan(0.15f));
            Assert.That(Mathf.Abs(femaleY - centerY), Is.LessThan(0.15f));
            Assert.That(Mathf.Abs(archerY - centerY), Is.LessThan(0.15f));

            // 外围林地有一定起伏抬升，但无 NaN/无穷大
            var hillY = LoginCampEnvironment.SampleLocalGroundY(24f, -22f);
            Assert.IsFalse(float.IsNaN(hillY));
            Assert.IsFalse(float.IsInfinity(hillY));
            Assert.Greater(hillY, centerY + 0.5f);
        }

        [Test]
        public void LoginCampConfig_ExposesAllRequiredAssetReferences()
        {
            var fields = typeof(LoginCampConfig).GetFields();
            var objRefs = 0;
            for (var i = 0; i < fields.Length; i++)
            {
                if (typeof(Object).IsAssignableFrom(fields[i].FieldType))
                    objRefs++;
            }
            Assert.GreaterOrEqual(objRefs, 35, "LoginCampConfig must bind all verified trees, rocks, VFX, heroes, and audio");
        }

        [Test]
        public void CampStateAndCameraEnums_CoverCompleteLifecycle()
        {
            Assert.AreEqual(8, System.Enum.GetValues(typeof(CampVisualState)).Length);
            Assert.AreEqual(9, System.Enum.GetValues(typeof(CampCameraShot)).Length);
            Assert.AreEqual(7, (int)CampCameraShot.EnterWorld);
            Assert.AreEqual(8, (int)CampCameraShot.ProvingGround);
            Assert.AreEqual(6, HeroCatalog.Count);
        }
    }
}
