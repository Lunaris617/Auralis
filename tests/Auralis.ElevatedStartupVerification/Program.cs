using System.IO;
using System.Reflection;
using System.Security.Principal;
using Auralis.App;

var type = typeof(DriverRecoveryClient).Assembly.GetType("Auralis.App.ConsoleStartup", true)!;
const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
string Field(string name) => (string)type.GetField(name, flags)!.GetValue(null)!;
object? Call(string name, object? value) => type.GetMethod(name, flags)!.Invoke(null, [value]);
int passed = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    passed++;
}
string direct = Field("DirectCommand"), scheduled = Field("ScheduledCommand"), task = Field("TaskName");
Check(task == "Auralis-ConsoleStartup-" + WindowsIdentity.GetCurrent().User!.Value, "The task is specific to the current Windows user");
Check(direct == $"\"{Path.Combine(AppContext.BaseDirectory, "Auralis.exe")}\" --startup", "Direct startup uses the current installed console");
Check(scheduled == Field("LegacyDirectCommand") + " --startup-task", "Scheduled login uses the windowless console launcher");
Check(Field("LegacyScheduledCommand") == $"\"{Path.Combine(Environment.SystemDirectory, "schtasks.exe")}\" /Run /TN \"{task}\"", "Scheduled startup requests only the fixed task");
Check((bool)Call("Matches", Field("LegacyScheduledCommand"))!, "The old Task Scheduler command is still recognized");
Check((string)Call("SelectCommand", null)! == direct, "Unconfigured startup retains direct launching");
Check((string)Call("SelectCommand", task)! == scheduled, "Registered startup uses Task Scheduler");
Check((string)Call("SelectCommand", task.ToUpperInvariant())! == scheduled, "The saved task name is compared without case sensitivity");
Check((string)Call("SelectCommand", "another-task")! == direct, "An unrelated task cannot be launched");
Check((bool)Call("Matches", direct)!, "Direct login startup remains recognized");
Check((bool)Call("Matches", Field("LegacyDirectCommand"))!, "Previous direct startup entries remain recognized");
Check((bool)Call("Matches", scheduled)!, "Scheduled startup keeps forced driver recovery enabled");
Check(!(bool)Call("Matches", null)!, "Missing startup is disabled");
Check(!(bool)Call("Matches", scheduled + " /extra")!, "Additional launcher arguments are rejected");
Console.WriteLine($"{passed} elevated startup checks passed. No tasks or registry settings were changed.");
