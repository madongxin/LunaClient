#if UNITY_EDITOR_WIN
using System;
using Luna.Auth;
using NUnit.Framework;

namespace Luna.Tests.EditMode
{
    public sealed class CampCredentialTests
    {
        [Test]
        public void RememberOnlyTheMatchingOwnerAndEndpoint()
        {
            var key = "test-" + Guid.NewGuid().ToString("N");
            var vault = new CampCredential(key);
            var other = new CampCredential(key + "-other");
            var secret = "试验" + Guid.NewGuid().ToString("N");
            try
            {
                Assert.IsFalse(vault.Matches("42"));
                Assert.IsFalse(vault.Save(0,secret));
                Assert.IsTrue(vault.Save(42,secret));
                Assert.IsTrue(new CampCredential(key).Matches("42"));
                Assert.IsFalse(other.TryLoad("42",out _));
                Assert.IsFalse(vault.TryLoad("43",out _));
                Assert.IsTrue(vault.TryLoad("42",out var value) && value == secret);
                Assert.IsTrue(vault.Save(43,secret+"a"));
                Assert.IsFalse(vault.Matches("42"));
                Assert.IsTrue(vault.TryLoad("43",out value) && value == secret+"a");
                Assert.IsTrue(vault.Forget());
                Assert.IsFalse(vault.TryLoad("43",out _));
                Assert.IsTrue(vault.Forget());
            }
            finally { vault.Forget(); }
        }
    }
}
#endif
