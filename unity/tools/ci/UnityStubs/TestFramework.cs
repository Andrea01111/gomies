// Surface MINIMALE de com.unity.test-framework (UnityEngine.TestRunner) pour compiler les tests
// hors éditeur (tools/ci/ci.py compile). Les tests [UnityTest] ne tournent que sous Unity (GameCI).
using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityEngine.TestTools
{
    [AttributeUsage(AttributeTargets.Method)]
    public class UnityTestAttribute : NUnit.Framework.TestAttribute { }
    [AttributeUsage(AttributeTargets.Method)]
    public class UnitySetUpAttribute : NUnit.Framework.SetUpAttribute { }
    [AttributeUsage(AttributeTargets.Method)]
    public class UnityTearDownAttribute : NUnit.Framework.TearDownAttribute { }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class UnityPlatformAttribute : Attribute
    {
        public UnityPlatformAttribute() { }
        public UnityPlatformAttribute(params RuntimePlatform[] include) { }
        public RuntimePlatform[] exclude { get; set; }
    }

    public static class LogAssert
    {
        public static bool ignoreFailingMessages { get; set; }
        public static void Expect(LogType type, string message) { }
        public static void Expect(LogType type, Regex message) { }
        public static void NoUnexpectedReceived() { }
    }
}
