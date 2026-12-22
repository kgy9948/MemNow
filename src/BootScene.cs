// MemNow 부팅 애니메이션 장면 (NowKit/Boot/gen_boot.py 가 만든 파일. 고치려면 거기서)
internal static class BootScene
{
    public static readonly int Light = 0xE064E0, Dark = 0x9A2BB5, Ms = 980;
    public static readonly string[] Parts =
    {
        "S|M35,39h38a4,4 0 0,1 4,4v16a4,4 0 0,1 -4,4h-38a4,4 0 0,1 -4,-4v-16a4,4 0 0,1 4,-4z|y 60 380 -30 0 b",
        "S|M40,63v8|a 370 420 0 1;tr 370 520 0 1",
        "S|M51,63v8|a 450 500 0 1;tr 450 600 0 1",
        "S|M68,63v8|a 530 580 0 1;tr 530 680 0 1",
        "F|M41.5,46h8.0a2.5,2.5 0 0,1 2.5,2.5v5.0a2.5,2.5 0 0,1 -2.5,2.5h-8.0a2.5,2.5 0 0,1 -2.5,-2.5v-5.0a2.5,2.5 0 0,1 2.5,-2.5z|y 60 380 -30 0 b;a 60 620 0.35 0.35;a 660 740 1 2.857;p 45.5 51;s 660 760 1 1.2;s 760 900 1 0.8333",
        "W|680",
    };
}
