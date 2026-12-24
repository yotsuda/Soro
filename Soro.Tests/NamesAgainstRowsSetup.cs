using System.Runtime.CompilerServices;

namespace Soro.Tests;

/// <summary>
/// Every test of this assembly holds what goes through a formula before it is worked out (the names nothing is called
/// by, Workbook.WrongName) against the rows: a formula said to read an unknown name is worked out all the same, and a
/// name said to be unknown that a row reads as something throws. So every book the tests calculate, the random edits
/// among them, says that the one never says more than the other. (Debug builds: the release build has no such door.)
/// </summary>
static class NamesAgainstRowsSetup
{
#if DEBUG
    [ModuleInitializer]
    internal static void Set() => (Workbook.NamesAgainstRows, Workbook.MemosDeep) = (true, true);
#endif
}
