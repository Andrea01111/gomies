// Point d'entrée NUnitLite : rend 0 si tous les tests passent.
using System.Reflection;
using NUnitLite;

public static class TestMain
{
    public static int Main(string[] args) => new AutoRun(typeof(TestMain).GetTypeInfo().Assembly).Execute(args);
}
