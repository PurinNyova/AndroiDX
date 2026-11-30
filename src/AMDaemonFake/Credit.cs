// SPDX-License-Identifier: GPL-3.0-only
// Hand-written credit members (listed in overrides.txt). No coin hardware on Android: both seats are free play.
namespace AMDaemon
{
    public static partial class Credit
    {
        private static readonly LazyCollection<CreditUnit> FreePlayers = new LazyCollection<CreditUnit>(() => 2, i => new CreditUnit());

        public static LazyCollection<CreditUnit> Players
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.Credit.Players"); return FreePlayers; }
        }
    }

    public sealed partial class CreditUnit
    {
        public static readonly int GameCostConfigCount = 8;
        public static readonly int PayCountLimit = 99;
        private static readonly LazyCollection<uint> NoCosts = new LazyCollection<uint>(() => GameCostConfigCount, i => 0u);

        internal CreditUnit() { }

        public uint AddableCoin { get { return 0; } }
        public uint CoinToCredit { get { return 1; } }
        public uint Credit { get { return 0; } }
        public LazyCollection<uint> GameCosts { get { return NoCosts; } }
        public bool IsFreePlay { get { return true; } }
        public bool IsZero { get { return false; } }
        public uint Remain { get { return 0; } }
        public bool IsGameCostEnough(int gameCostIndex) { return true; }
        public bool IsGameCostEnough(int gameCostIndex, int count) { return true; }
        public bool PayGameCost(int gameCostIndex) { return true; }
        public bool PayGameCost(int gameCostIndex, int count) { return true; }
        public override string ToString() { return "CreditUnit(FreePlay)"; }
    }
}
