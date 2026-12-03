using System;
using System.Reflection;
class Check {
  static int Main(string[] args) {
    var asm = Assembly.LoadFrom(args[0]);
    Console.WriteLine("Assembly: " + asm.FullName);
    Type[] types;
    try { types = asm.GetTypes(); }
    catch (ReflectionTypeLoadException ex) {
      Console.WriteLine("LOADER EX: " + ex.Message);
      foreach (var le in ex.LoaderExceptions) Console.WriteLine("  LE: " + (le==null?"null":le.Message));
      types = ex.Types;
    }
    Console.WriteLine("Type count: " + (types == null ? -1 : types.Length));
    int skipCount = 0;
    int patchClassCount = 0;
    if (types != null) foreach (var t in types) {
      if (t == null) { Console.WriteLine("TYPE: <null>"); continue; }
      var attrs = t.GetCustomAttributes(false);
      foreach (var a in attrs) {
        if (a.GetType().FullName.Contains("HarmonyPatch")) { patchClassCount++; Console.WriteLine("PATCH CLASS: " + t.FullName); }
      }
      foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)) {
        if (m.Name == "Skip" && m.IsStatic) { skipCount++; Console.WriteLine("STATIC Skip: " + t.FullName + "." + m.Name); }
      }
      Console.WriteLine("TYPE: " + t.FullName);
    }
    Console.WriteLine("Static Skip count: " + skipCount);
    Console.WriteLine("Patch class count: " + patchClassCount);
    return 0;
  }
}
