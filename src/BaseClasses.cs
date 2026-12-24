using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using MelonLoader;

namespace SyncLib
{
    internal static class BaseClasses
    {
        internal static void Prepare()
        {
            string self = typeof(BaseClasses).Assembly.GetName().Name;
            foreach (MelonAssembly m in MelonAssembly.LoadedAssemblies)
            {
                Assembly a = m.Assembly;
                if (a == null || !Uses(a, self)) continue;
                List<string> done = new List<string>();
                foreach (Type t in Types(a))
                {
                    try
                    {
                        Type b = t.BaseType;
                        if (b == null || b.Assembly == a || b.ContainsGenericParameters || b == typeof(Il2CppObjectBase) || !typeof(Il2CppObjectBase).IsAssignableFrom(b)) continue;
                        if (done.Contains(b.Name)) continue;
                        IntPtr c = Il2CppClassPointerStore.GetNativeClassPointer(b);
                        if (c == IntPtr.Zero) continue;
                        IL2CPP.il2cpp_class_get_method_from_name(c, ".ctor", 0);
                        done.Add(b.Name);
                    }
                    catch (Exception e) { Core.Warn("could not prepare the game class under " + t.Name + " of " + a.GetName().Name + ": " + e.Message); }
                }
                if (done.Count > 0) Core.Log("prepared the game classes " + a.GetName().Name + " builds on: " + string.Join(", ", done.ToArray()));
            }
        }

        static bool Uses(Assembly a, string name)
        {
            foreach (AssemblyName r in a.GetReferencedAssemblies()) if (r.Name == name) return true;
            return false;
        }

        static List<Type> Types(Assembly a)
        {
            Type[] all;
            try { all = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { all = e.Types; }
            List<Type> found = new List<Type>();
            foreach (Type t in all) if (t != null) found.Add(t);
            return found;
        }
    }
}
