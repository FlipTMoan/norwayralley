using System; using System.Linq; using System.Reflection;
public class TestAttribute : Attribute { }
public class Shim
{
    [Test] public void Run()
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; Environment.SetEnvironmentVariable("RALLY_DATA", Environment.GetEnvironmentVariable("SCAN_DATA")); var t = new Rally.Tests.World.RoomUnderBridgesTests();
        void Call(string name, Action a) { try { a(); Console.WriteLine("ok   " + name); } catch (Exception e) { var x = e is TargetInvocationException i ? i.InnerException : e; Console.WriteLine("FAIL " + name + ": " + x.GetType().Name + " " + x.Message.Replace("\n", " ")); } }
        foreach (var m in t.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            var cases = m.GetCustomAttributes().Where(a => a.GetType().Name == "TestCaseAttribute").ToArray();
            if (cases.Length > 0) foreach (var c in cases) { var g = ((object[])c.GetType().GetProperty("Arguments").GetValue(c)).Zip(m.GetParameters(), (v, p) => Convert.ChangeType(v, p.ParameterType)).ToArray(); Call(m.Name + "(" + g[0] + ")", () => m.Invoke(t, g)); }
            else Call(m.Name, () => m.Invoke(t, null));
        }
    }
}
