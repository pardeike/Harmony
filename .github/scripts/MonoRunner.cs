// Runs an NUnit test assembly in the process that starts this program, for example under mono.exe.
static class MonoRunner
{
	static int Main(string[] args) => new NUnitLite.TextRunner().Execute(args);
}
