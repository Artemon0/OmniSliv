namespace OmniDesk.Services;

public sealed record ProcInfo(int Pid, string Name, string Title, long Memory, double Cpu, int Threads, string? Path);
