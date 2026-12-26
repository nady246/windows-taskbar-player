using System;
namespace TaskbarPlayer.Tests
{
    public static class T
    {
        public static int Passed, Failed;
        public static void Ok(bool condition, string name)
        {
            if (condition) { Passed++; return; }
            Failed++; Console.WriteLine("FAIL " + name);
        }
        public static void Eq<V>(V expected, V actual, string name)
        {
            Ok(object.Equals(expected, actual), name + " (expected " + expected + ", got " + actual + ")");
        }
        public static void Case(string name, Action body)
        {
            try { body(); }
            catch (Exception e) { Failed++; Console.WriteLine("FAIL " + name + ": " + e.GetType().Name + " " + e.Message); }
        }
    }
}
