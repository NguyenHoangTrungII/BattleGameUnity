using System;

// Phần nhỏ của NUnit mà các bài test dùng tới. Trong Unity, các bài test biên dịch với NUnit thật.
namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestCaseSourceAttribute : Attribute
    {
        public readonly string Source;
        public TestCaseSourceAttribute(string source) { Source = source; }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class CategoryAttribute : Attribute
    {
        public readonly string Name;
        public CategoryAttribute(string name) { Name = name; }
    }

    public sealed class AssertionException : Exception { public AssertionException(string message) : base(message) { } }
    public delegate void TestDelegate();

    public static class Assert
    {
        public static void Fail(string message) => throw new AssertionException(message);

        public static void IsTrue(bool value, string message = null)
        {
            if (!value) Fail(message ?? "cần true");
        }

        public static void IsFalse(bool value, string message = null)
        {
            if (value) Fail(message ?? "cần false");
        }

        public static void AreEqual(object expected, object actual, string message = null)
        {
            bool numbers = expected is IConvertible && actual is IConvertible && !(expected is string) && !(actual is string)
                && !(expected is Enum);
            if (numbers ? Convert.ToDouble(expected) == Convert.ToDouble(actual) : Equals(expected, actual)) return;
            Fail((message == null ? "" : message + " — ") + "cần " + expected + ", được " + actual);
        }

        public static T Throws<T>(TestDelegate code) where T : Exception
        {
            try
            {
                code();
            }
            catch (T e)
            {
                return e;
            }
            catch (Exception e)
            {
                Fail("cần lỗi " + typeof(T).Name + ", gặp " + e.GetType().Name + ": " + e.Message);
            }
            Fail("cần lỗi " + typeof(T).Name + " nhưng không có lỗi nào");
            return null;
        }
    }

    public static class StringAssert
    {
        public static void Contains(string expected, string actual)
        {
            if (actual == null || !actual.Contains(expected)) Assert.Fail("cần có \"" + expected + "\" trong \"" + actual + "\"");
        }
    }
}
