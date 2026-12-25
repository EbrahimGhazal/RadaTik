namespace RadaTik.Domain.MikroTikProgramming;

public enum MikroTikProgramWorkMode : byte
{
    FullBuild = 1,
    Additive = 2
}

public enum MikroTikProgramTargetMode : byte
{
    Fresh = 1,
    Existing = 2
}

public enum MikroTikProgramStatus : byte
{
    Draft = 0,
    Ready = 1,
    Archived = 2
}

public enum WanAddressingMode : byte
{
    DhcpClient = 1,
    Static = 2,
    PppoeClient = 3
}

public enum SpeedEnforcementMode : byte
{
    PppProfileRateLimit = 1,
    SimpleQueue = 2,
    PcqFairUse = 3
}

public enum WifiPackageKind : byte
{
    None = 0,
    LegacyWireless = 1,
    WifiWave2 = 2,
    WifiQcom = 3
}
