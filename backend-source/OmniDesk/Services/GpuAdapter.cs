namespace OmniDesk.Services;

public sealed record GpuAdapter(string Name, string Luid, uint VendorId, uint DeviceId, ulong DedicatedMemory, ulong SharedMemory);
