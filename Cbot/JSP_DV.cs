// ╔══════════════════════════════════════════════════════════════════════════╗
// ║             JSP_VX — cTrader cBot  v3.0  ENHANCED EDITION               ║
// ║                                                                          ║
// ║  NEW IN v3.0 — Seven enhancement layers stacked on the v2.0 core        ║
// ║                                                                          ║
// ║  LAYER 1 — Per-hour trading time gate                                    ║
// ║    Each of the 24 UTC hours can be individually enabled/disabled.        ║
// ║    No trades open during disabled hours; existing positions are held.    ║
// ║                                                                          ║
// ║  LAYER 2 — Session-based trading gate                                    ║
// ║    Three named sessions: Tokyo (00-09 UTC), London (08-17 UTC),          ║
// ║    New York (13-22 UTC). A session overlap boost multiplier rewards       ║
// ║    the London/NY overlap window (13-17 UTC) with higher signal scores.   ║
// ║                                                                          ║
// ║  LAYER 3 — RSI + ATR entry quality gate                                  ║
// ║    RSI filters overbought/oversold entries against the trend direction.  ║
// ║    ATR minimum/maximum filters block entries in dangerously low or       ║
// ║    explosive volatility environments.                                     ║
// ║                                                                          ║
// ║  LAYER 4 — Fibonacci retracement confluence                              ║
// ║    Detects swing Hi/Lo over a configurable lookback window.              ║
// ║    Standard Fib levels (23.6 / 38.2 / 50 / 61.8 / 78.6%) are           ║
// ║    projected. Entry near a Fib zone boosts signal score; the             ║
// ║    61.8% "golden ratio" level adds the maximum bonus.                   ║
// ║                                                                          ║
// ║  LAYER 5 — Gann angle support/resistance bands                           ║
// ║    Projects 1×1 (45°), 1×2, and 2×1 Gann angles from the last pivot.   ║
// ║    When price is near a Gann band that agrees with MA direction, the     ║
// ║    signal score is boosted. Configurable price-per-unit scale.           ║
// ║                                                                          ║
// ║  LAYER 6 — Signal score gate                                             ║
// ║    Each factor (MA direction, RSI, ATR, Fib, Gann, session) contributes ║
// ║    points. A trade only opens when the total score meets the             ║
// ║    MinEntryScore threshold (default 4 / 8 max). This is the primary     ║
// ║    mechanism for filtering low-probability entries.                      ║
// ║                                                                          ║
// ║  LAYER 7 — ATR-adaptive SL/TP + trailing stop + break-even              ║
// ║    SL and TP are scaled to ATR instead of fixed pips, so they widen     ║
// ║    in volatile markets and tighten in quiet ones. A break-even shift     ║
// ║    locks in profit once price moves 1× ATR in the trade's favour.       ║
// ║    A trailing stop step of 0.5× ATR then follows the price.             ║
// ║                                                                          ║
// ║  CALIBRATION GUIDE                                                       ║
// ║   1. Start with MinEntryScore = 3 and widen to 5+ once you see the      ║
// ║      DiagLog output and understand typical scores on your chart.         ║
// ║   2. Enable only Tokyo or London session first; add NY overlap later.   ║
// ║   3. FibLookback = 20–50 bars on Range/Renko charts.                    ║
// ║   4. GannPivotLookback = 10–30 bars.                                    ║
// ║   5. ATRPeriod = 14; ATR multipliers SL=1.5, TP=2.5 are good defaults. ║
// ╚══════════════════════════════════════════════════════════════════════════╝

using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;
using cAlgo.API.Indicators;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    public enum PriceSource
    {
        Close,
        Open,
        High,
        Low,
        Median,    // (High + Low) / 2
        Typical,   // (High + Low + Close) / 3
        Weighted   // (High + Low + Close + Close) / 4
    }

    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class JSP_VX_Enhanced : Robot
    {
        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Main Strategy (unchanged from v2.0)
        // ══════════════════════════════════════════════════════════════
        [Parameter("Continuation Blow (price units)", Group = "Main Strategy", DefaultValue = 10.0, MinValue = 0.0001)]
        public double InpContinuationBlow { get; set; }

        [Parameter("Enable Hold Positions", Group = "Main Strategy", DefaultValue = false)]
        public bool InpEnableHold { get; set; }

        [Parameter("Max Held Positions (Hold mode)", Group = "Main Strategy", DefaultValue = 3, MinValue = 1)]
        public int InpHoldCount { get; set; }

        [Parameter("Lot Size (Volume in lots)", Group = "Main Strategy", DefaultValue = 0.01, MinValue = 0.001, Step = 0.001)]
        public double InpLotSize { get; set; }

        [Parameter("Label (Magic equivalent)", Group = "Main Strategy", DefaultValue = "JSP_Main")]
        public string InpLabel { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Main SL/TP  (legacy fixed-pip mode)
        //  NOTE: When ATR adaptive mode is enabled these are ignored.
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Stop Loss (Main)", Group = "Main SL/TP", DefaultValue = false)]
        public bool InpEnableSL { get; set; }

        [Parameter("Stop Loss in pips (Main)", Group = "Main SL/TP", DefaultValue = 50.0, MinValue = 0)]
        public double InpSLPips { get; set; }

        [Parameter("Enable Take Profit (Main)", Group = "Main SL/TP", DefaultValue = false)]
        public bool InpEnableTP { get; set; }

        [Parameter("Take Profit in pips (Main)", Group = "Main SL/TP", DefaultValue = 50.0, MinValue = 0)]
        public double InpTPPips { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Correction Strategy
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Correction Feature", Group = "Correction Strategy", DefaultValue = true)]
        public bool InpEnableCorrection { get; set; }

        [Parameter("Correction Step Blow (ladder spacing)", Group = "Correction Strategy", DefaultValue = 10.0, MinValue = 0.0001)]
        public double InpCorrectionStepBlow { get; set; }

        [Parameter("Correction Lot Size", Group = "Correction Strategy", DefaultValue = 0.01, MinValue = 0.001, Step = 0.001)]
        public double InpCorrectionLotSize { get; set; }

        [Parameter("Correction Label", Group = "Correction Strategy", DefaultValue = "JSP_Corr")]
        public string InpCorrLabel { get; set; }

        [Parameter("Enable Stop Loss (Correction)", Group = "Correction SL/TP", DefaultValue = false)]
        public bool InpCorrEnableSL { get; set; }

        [Parameter("Stop Loss in pips (Correction)", Group = "Correction SL/TP", DefaultValue = 30.0, MinValue = 0)]
        public double InpCorrSLPips { get; set; }

        [Parameter("Enable Take Profit (Correction)", Group = "Correction SL/TP", DefaultValue = false)]
        public bool InpCorrEnableTP { get; set; }

        [Parameter("Take Profit in pips (Correction)", Group = "Correction SL/TP", DefaultValue = 30.0, MinValue = 0)]
        public double InpCorrTPPips { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Major MA
        // ══════════════════════════════════════════════════════════════
        [Parameter("Major MA Period", Group = "Major MA (Trend Direction)", DefaultValue = 6, MinValue = 1, MaxValue = 500)]
        public int InpMajorMAPeriod { get; set; }

        [Parameter("Major MA Type", Group = "Major MA (Trend Direction)", DefaultValue = MovingAverageType.Exponential)]
        public MovingAverageType InpMajorMAType { get; set; }

        [Parameter("Major MA Source", Group = "Major MA (Trend Direction)", DefaultValue = PriceSource.Close)]
        public PriceSource InpMajorMASourceType { get; set; }

        [Parameter("Major Sync Bar Close (RECOMMENDED: true)", Group = "Major MA (Trend Direction)", DefaultValue = true)]
        public bool InpMajorSyncBarClose { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Minor MA
        // ══════════════════════════════════════════════════════════════
        [Parameter("Minor MA Period", Group = "Minor MA (Correction Direction)", DefaultValue = 3, MinValue = 1, MaxValue = 500)]
        public int InpMinorMAPeriod { get; set; }

        [Parameter("Minor MA Type", Group = "Minor MA (Correction Direction)", DefaultValue = MovingAverageType.Exponential)]
        public MovingAverageType InpMinorMAType { get; set; }

        [Parameter("Minor MA Source", Group = "Minor MA (Correction Direction)", DefaultValue = PriceSource.Close)]
        public PriceSource InpMinorMASourceType { get; set; }

        [Parameter("Minor Sync Bar Close (RECOMMENDED: true)", Group = "Minor MA (Correction Direction)", DefaultValue = true)]
        public bool InpMinorSyncBarClose { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — MA Slope Zones
        // ══════════════════════════════════════════════════════════════
        [Parameter("Major Outer Zone (0=disabled)", Group = "Major MA Slope Zones", DefaultValue = 0.0, MinValue = 0)]
        public double InpMajorOuterZone { get; set; }

        [Parameter("Major Inner Zone (0=disabled)", Group = "Major MA Slope Zones", DefaultValue = 0.0, MinValue = 0)]
        public double InpMajorInnerZone { get; set; }

        [Parameter("Minor Outer Zone (0=disabled)", Group = "Minor MA Slope Zones", DefaultValue = 0.0, MinValue = 0)]
        public double InpMinorOuterZone { get; set; }

        [Parameter("Minor Inner Zone (0=disabled)", Group = "Minor MA Slope Zones", DefaultValue = 0.0, MinValue = 0)]
        public double InpMinorInnerZone { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Kalman Filter
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Kalman Filter (Major MA)", Group = "Kalman Filter - Major MA", DefaultValue = false)]
        public bool InpMajorKalmanEnable { get; set; }

        [Parameter("Process Noise Q (Major)", Group = "Kalman Filter - Major MA", DefaultValue = 0.01, MinValue = 0.0001)]
        public double InpMajorKalmanQ { get; set; }

        [Parameter("Measurement Noise R (Major)", Group = "Kalman Filter - Major MA", DefaultValue = 0.1, MinValue = 0.0001)]
        public double InpMajorKalmanR { get; set; }

        [Parameter("Initial Error Estimate P0 (Major)", Group = "Kalman Filter - Major MA", DefaultValue = 1.0, MinValue = 0.0001)]
        public double InpMajorKalmanP0 { get; set; }

        [Parameter("Enable Kalman Filter (Minor MA)", Group = "Kalman Filter - Minor MA", DefaultValue = false)]
        public bool InpMinorKalmanEnable { get; set; }

        [Parameter("Process Noise Q (Minor)", Group = "Kalman Filter - Minor MA", DefaultValue = 0.01, MinValue = 0.0001)]
        public double InpMinorKalmanQ { get; set; }

        [Parameter("Measurement Noise R (Minor)", Group = "Kalman Filter - Minor MA", DefaultValue = 0.1, MinValue = 0.0001)]
        public double InpMinorKalmanR { get; set; }

        [Parameter("Initial Error Estimate P0 (Minor)", Group = "Kalman Filter - Minor MA", DefaultValue = 1.0, MinValue = 0.0001)]
        public double InpMinorKalmanP0 { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 1 — PER-HOUR TRADING TIME GATE
        //  Enable each UTC hour individually. Disabled hours = no new
        //  trades; existing positions continue to be managed.
        // ══════════════════════════════════════════════════════════════
        [Parameter("Hour 00 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH00 { get; set; }
        [Parameter("Hour 01 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH01 { get; set; }
        [Parameter("Hour 02 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH02 { get; set; }
        [Parameter("Hour 03 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH03 { get; set; }
        [Parameter("Hour 04 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH04 { get; set; }
        [Parameter("Hour 05 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH05 { get; set; }
        [Parameter("Hour 06 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH06 { get; set; }
        [Parameter("Hour 07 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH07 { get; set; }
        [Parameter("Hour 08 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH08 { get; set; }
        [Parameter("Hour 09 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH09 { get; set; }
        [Parameter("Hour 10 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH10 { get; set; }
        [Parameter("Hour 11 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH11 { get; set; }
        [Parameter("Hour 12 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH12 { get; set; }
        [Parameter("Hour 13 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH13 { get; set; }
        [Parameter("Hour 14 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH14 { get; set; }
        [Parameter("Hour 15 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH15 { get; set; }
        [Parameter("Hour 16 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = true)]  public bool InpH16 { get; set; }
        [Parameter("Hour 17 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH17 { get; set; }
        [Parameter("Hour 18 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH18 { get; set; }
        [Parameter("Hour 19 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH19 { get; set; }
        [Parameter("Hour 20 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH20 { get; set; }
        [Parameter("Hour 21 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH21 { get; set; }
        [Parameter("Hour 22 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH22 { get; set; }
        [Parameter("Hour 23 (UTC) enabled", Group = "Trading Hours (UTC)", DefaultValue = false)] public bool InpH23 { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 2 — SESSION GATES
        //  Sessions overlap → score bonus applied in signal engine.
        //  Tokyo  : 00:00–09:00 UTC
        //  London : 08:00–17:00 UTC
        //  New York: 13:00–22:00 UTC
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Tokyo Session", Group = "Session Gates", DefaultValue = false)]
        public bool InpEnableTokyo { get; set; }

        [Parameter("Enable London Session", Group = "Session Gates", DefaultValue = true)]
        public bool InpEnableLondon { get; set; }

        [Parameter("Enable New York Session", Group = "Session Gates", DefaultValue = true)]
        public bool InpEnableNewYork { get; set; }

        [Parameter("Session Overlap Score Bonus (0=off)", Group = "Session Gates", DefaultValue = 1, MinValue = 0, MaxValue = 2)]
        public int InpSessionOverlapBonus { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 3 — RSI FILTER
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable RSI Filter", Group = "RSI Filter", DefaultValue = true)]
        public bool InpEnableRSI { get; set; }

        [Parameter("RSI Period", Group = "RSI Filter", DefaultValue = 14, MinValue = 2, MaxValue = 200)]
        public int InpRSIPeriod { get; set; }

        [Parameter("RSI Overbought level (sell only above this)", Group = "RSI Filter", DefaultValue = 60.0, MinValue = 50.0, MaxValue = 90.0)]
        public double InpRSIOverbought { get; set; }

        [Parameter("RSI Oversold level (buy only below this)", Group = "RSI Filter", DefaultValue = 40.0, MinValue = 10.0, MaxValue = 50.0)]
        public double InpRSIOversold { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 3 — ATR FILTER
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable ATR Volatility Filter", Group = "ATR Filter", DefaultValue = true)]
        public bool InpEnableATRFilter { get; set; }

        [Parameter("ATR Period", Group = "ATR Filter", DefaultValue = 14, MinValue = 2, MaxValue = 200)]
        public int InpATRPeriod { get; set; }

        [Parameter("ATR Minimum (0=disabled, price units)", Group = "ATR Filter", DefaultValue = 0.0, MinValue = 0)]
        public double InpATRMin { get; set; }

        [Parameter("ATR Maximum (0=disabled, price units)", Group = "ATR Filter", DefaultValue = 0.0, MinValue = 0)]
        public double InpATRMax { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 4 — FIBONACCI CONFLUENCE
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Fibonacci Filter", Group = "Fibonacci", DefaultValue = true)]
        public bool InpEnableFib { get; set; }

        [Parameter("Fib Lookback (bars for swing Hi/Lo)", Group = "Fibonacci", DefaultValue = 30, MinValue = 5, MaxValue = 500)]
        public int InpFibLookback { get; set; }

        [Parameter("Fib Zone Tolerance (price units)", Group = "Fibonacci", DefaultValue = 5.0, MinValue = 0.0001)]
        public double InpFibTolerance { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 5 — GANN ANGLES
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Gann Angle Filter", Group = "Gann Angles", DefaultValue = true)]
        public bool InpEnableGann { get; set; }

        [Parameter("Gann Pivot Lookback (bars)", Group = "Gann Angles", DefaultValue = 20, MinValue = 5, MaxValue = 200)]
        public int InpGannPivotLookback { get; set; }

        [Parameter("Gann Price Per Unit (scale factor)", Group = "Gann Angles", DefaultValue = 1.0, MinValue = 0.0001)]
        public double InpGannPricePerUnit { get; set; }

        [Parameter("Gann Band Tolerance (price units)", Group = "Gann Angles", DefaultValue = 5.0, MinValue = 0.0001)]
        public double InpGannTolerance { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 6 — SIGNAL SCORE ENGINE
        // ══════════════════════════════════════════════════════════════
        [Parameter("Minimum Entry Score (0=disabled, max=8)", Group = "Signal Score", DefaultValue = 4, MinValue = 0, MaxValue = 8)]
        public int InpMinEntryScore { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 7 — ATR-ADAPTIVE SL/TP + TRAILING
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable ATR-Adaptive SL/TP", Group = "ATR Adaptive SL/TP", DefaultValue = true)]
        public bool InpEnableATRSLTP { get; set; }

        [Parameter("ATR SL Multiplier", Group = "ATR Adaptive SL/TP", DefaultValue = 1.5, MinValue = 0.1, MaxValue = 10.0)]
        public double InpATRSLMultiplier { get; set; }

        [Parameter("ATR TP Multiplier", Group = "ATR Adaptive SL/TP", DefaultValue = 2.5, MinValue = 0.1, MaxValue = 20.0)]
        public double InpATRTPMultiplier { get; set; }

        [Parameter("Enable Break-Even Shift", Group = "ATR Adaptive SL/TP", DefaultValue = true)]
        public bool InpEnableBreakEven { get; set; }

        [Parameter("Break-Even ATR Trigger (×ATR profit to shift SL to entry)", Group = "ATR Adaptive SL/TP", DefaultValue = 1.0, MinValue = 0.1)]
        public double InpBEATRTrigger { get; set; }

        [Parameter("Enable Trailing Stop", Group = "ATR Adaptive SL/TP", DefaultValue = true)]
        public bool InpEnableTrailing { get; set; }

        [Parameter("Trailing Step (×ATR)", Group = "ATR Adaptive SL/TP", DefaultValue = 0.5, MinValue = 0.1)]
        public double InpTrailingATRStep { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  PARAMETERS — Diagnostics
        // ══════════════════════════════════════════════════════════════
        [Parameter("Enable Diagnostic Log", Group = "Diagnostics", DefaultValue = true)]
        public bool InpDiagLog { get; set; }

        [Parameter("Diag Log Every N Bars", Group = "Diagnostics", DefaultValue = 1, MinValue = 1)]
        public int InpDiagEveryN { get; set; }

        // ══════════════════════════════════════════════════════════════
        //  ENUMS
        // ══════════════════════════════════════════════════════════════
        private enum TrendDir { None = 0, Buy = 1, Sell = -1 }
        private enum ZoneState { Active = 0, Hold = 1, Close = 2 }

        // ══════════════════════════════════════════════════════════════
        //  KALMAN STATE
        // ══════════════════════════════════════════════════════════════
        private class KalmanState
        {
            public double X;
            public double P;
            public bool Initialized;

            public void Reset() { X = 0; P = 0; Initialized = false; }

            public double Update(double measurement, double Q, double R)
            {
                if (!Initialized)
                {
                    X = measurement;
                    P = R > 0 ? R : 1.0;
                    Initialized = true;
                    return X;
                }
                double pPrior = P + Q;
                double K = pPrior / (pPrior + R);
                X = X + K * (measurement - X);
                P = (1.0 - K) * pPrior;
                return X;
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  GLOBAL STATE
        // ══════════════════════════════════════════════════════════════
        private TrendDir _trend = TrendDir.None;
        private double   _lastLevel = 0.0;

        private bool     _corrActive = false;
        private TrendDir _corrDir    = TrendDir.None;
        private double   _corrLevel  = 0.0;

        private double _majorSlope = 0.0;
        private double _minorSlope = 0.0;
        private TrendDir _lastMajorDir = TrendDir.None;

        private MovingAverage _maMajor;
        private MovingAverage _maMinor;
        private DataSeries    _majorSrc;
        private DataSeries    _minorSrc;

        private KalmanState        _kalmanMajor    = new KalmanState();
        private KalmanState        _kalmanMinor    = new KalmanState();
        private readonly List<double> _kalmanBufMajor = new List<double>();
        private readonly List<double> _kalmanBufMinor = new List<double>();

        // New indicators (v3.0)
        private RelativeStrengthIndex _rsiIndicator;
        private AverageTrueRange      _atrIndicator;

        // Hour-enable lookup built at OnStart
        private bool[] _hourEnabled = new bool[24];

        private double _prevBarHigh = 0.0;
        private double _prevBarLow  = 0.0;
        private int    _diagBarCount = 0;

        // Gann pivot state
        private double _gannPivotPrice = 0.0;
        private int    _gannPivotBar   = 0;
        private bool   _gannPivotIsHigh = false;

        // ══════════════════════════════════════════════════════════════
        //  PRICE SOURCE RESOLVER
        // ══════════════════════════════════════════════════════════════
        private DataSeries ResolvePriceSource(PriceSource src)
        {
            switch (src)
            {
                case PriceSource.Open:     return Bars.OpenPrices;
                case PriceSource.High:     return Bars.HighPrices;
                case PriceSource.Low:      return Bars.LowPrices;
                case PriceSource.Median:   return Bars.MedianPrices;
                case PriceSource.Typical:  return Bars.TypicalPrices;
                case PriceSource.Weighted: return Bars.WeightedPrices;
                default:                   return Bars.ClosePrices;
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  OnStart
        // ══════════════════════════════════════════════════════════════
        protected override void OnStart()
        {
            if (InpContinuationBlow <= 0)
                throw new InvalidOperationException("Continuation Blow must be > 0");
            if (InpMajorMAPeriod < 1 || InpMinorMAPeriod < 1)
                throw new InvalidOperationException("MA Periods must be >= 1");

            _majorSrc = ResolvePriceSource(InpMajorMASourceType);
            _minorSrc = ResolvePriceSource(InpMinorMASourceType);

            _maMajor = Indicators.MovingAverage(_majorSrc, InpMajorMAPeriod, InpMajorMAType);
            _maMinor = Indicators.MovingAverage(_minorSrc, InpMinorMAPeriod, InpMinorMAType);

            // New indicators
            _rsiIndicator = Indicators.RelativeStrengthIndex(Bars.ClosePrices, InpRSIPeriod);
            _atrIndicator = Indicators.AverageTrueRange(InpATRPeriod, MovingAverageType.Simple);

            if (InpMajorKalmanEnable)
            {
                _kalmanMajor.Reset();
                _kalmanMajor.P = InpMajorKalmanP0;
                BuildKalmanBuffer(_kalmanBufMajor, _kalmanMajor, _majorSrc,
                                  InpMajorKalmanQ, InpMajorKalmanR);
            }
            if (InpMinorKalmanEnable)
            {
                _kalmanMinor.Reset();
                _kalmanMinor.P = InpMinorKalmanP0;
                BuildKalmanBuffer(_kalmanBufMinor, _kalmanMinor, _minorSrc,
                                  InpMinorKalmanQ, InpMinorKalmanR);
            }

            // Build hour-enable array
            bool[] hourParams = {
                InpH00, InpH01, InpH02, InpH03, InpH04, InpH05,
                InpH06, InpH07, InpH08, InpH09, InpH10, InpH11,
                InpH12, InpH13, InpH14, InpH15, InpH16, InpH17,
                InpH18, InpH19, InpH20, InpH21, InpH22, InpH23
            };
            for (int i = 0; i < 24; i++) _hourEnabled[i] = hourParams[i];

            string chartCtx = DetectChartContext();
            Print($"══════════════════════════════════════════");
            Print($"JSP_VX v3.0 Enhanced | {SymbolName} | {chartCtx}");
            Print($"  Sessions: Tokyo={InpEnableTokyo} London={InpEnableLondon} NY={InpEnableNewYork} OverlapBonus={InpSessionOverlapBonus}");
            Print($"  RSI: {InpEnableRSI} (P={InpRSIPeriod} OB={InpRSIOverbought} OS={InpRSIOversold})");
            Print($"  ATR Filter: {InpEnableATRFilter} (P={InpATRPeriod} Min={InpATRMin} Max={InpATRMax})");
            Print($"  Fibonacci: {InpEnableFib} (Lookback={InpFibLookback} Tol={InpFibTolerance})");
            Print($"  Gann: {InpEnableGann} (PivotLB={InpGannPivotLookback} Scale={InpGannPricePerUnit} Tol={InpGannTolerance})");
            Print($"  MinEntryScore: {InpMinEntryScore}/8");
            Print($"  ATR SL/TP: {InpEnableATRSLTP} (SL×{InpATRSLMultiplier} TP×{InpATRTPMultiplier})");
            Print($"  BreakEven: {InpEnableBreakEven} (trigger {InpBEATRTrigger}×ATR)");
            Print($"  Trailing: {InpEnableTrailing} (step {InpTrailingATRStep}×ATR)");
            Print($"══════════════════════════════════════════");
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 1 — HOUR / SESSION GATE
        // ══════════════════════════════════════════════════════════════
        private bool IsHourAllowed()
        {
            int h = Server.Time.Hour;
            return _hourEnabled[h];
        }

        private bool IsSessionAllowed()
        {
            int h = Server.Time.Hour;
            bool tokyo  = (h >= 0  && h < 9);
            bool london = (h >= 8  && h < 17);
            bool ny     = (h >= 13 && h < 22);

            if (InpEnableTokyo  && tokyo)  return true;
            if (InpEnableLondon && london) return true;
            if (InpEnableNewYork && ny)    return true;

            // If all sessions disabled, treat as always-allowed
            if (!InpEnableTokyo && !InpEnableLondon && !InpEnableNewYork) return true;

            return false;
        }

        private bool IsLondonNYOverlap()
        {
            int h = Server.Time.Hour;
            return (h >= 13 && h < 17);
        }

        private bool IsTimeAllowed()
        {
            return IsHourAllowed() && IsSessionAllowed();
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 3 — RSI CHECK
        //  Buy entries: RSI must be below OversoldLevel (price has room to rise)
        //  Sell entries: RSI must be above OverboughtLevel (price has room to fall)
        // ══════════════════════════════════════════════════════════════
        private bool IsRSIFavourable(TrendDir dir)
        {
            if (!InpEnableRSI) return true;
            if (_rsiIndicator.Result.Count < 2) return true;

            double rsi = _rsiIndicator.Result.Last(1);
            if (double.IsNaN(rsi)) return true;

            if (dir == TrendDir.Buy)  return rsi < InpRSIOversold;
            if (dir == TrendDir.Sell) return rsi > InpRSIOverbought;
            return true;
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 3 — ATR FILTER
        // ══════════════════════════════════════════════════════════════
        private bool IsATRInRange(out double atrValue)
        {
            atrValue = 0;
            if (!InpEnableATRFilter) return true;
            if (_atrIndicator.Result.Count < 2) return true;

            atrValue = _atrIndicator.Result.Last(1);
            if (double.IsNaN(atrValue) || atrValue <= 0) return true;

            if (InpATRMin > 0 && atrValue < InpATRMin) return false;
            if (InpATRMax > 0 && atrValue > InpATRMax) return false;
            return true;
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 4 — FIBONACCI CONFLUENCE
        //  Returns score contribution: 0=not near any level, 1=near
        //  23.6/38.2/50/78.6%, 2=near 61.8% (golden ratio)
        // ══════════════════════════════════════════════════════════════
        private static readonly double[] FibLevels = { 0.236, 0.382, 0.500, 0.618, 0.786 };

        private int GetFibScore(double currentPrice)
        {
            if (!InpEnableFib) return 0;

            int lookback = InpFibLookback;
            if (Bars.Count < lookback + 2) return 0;

            double swingHigh = double.MinValue;
            double swingLow  = double.MaxValue;

            for (int i = 1; i <= lookback; i++)
            {
                double h = Bars.HighPrices.Last(i);
                double l = Bars.LowPrices.Last(i);
                if (h > swingHigh) swingHigh = h;
                if (l < swingLow)  swingLow  = l;
            }

            if (swingHigh <= swingLow) return 0;
            double range = swingHigh - swingLow;

            int bestScore = 0;
            foreach (double fib in FibLevels)
            {
                double level = swingLow + range * fib;
                if (Math.Abs(currentPrice - level) <= InpFibTolerance)
                {
                    int s = Math.Abs(fib - 0.618) < 0.001 ? 2 : 1;
                    if (s > bestScore) bestScore = s;
                }
            }
            return bestScore;
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 5 — GANN ANGLES
        //  Projects three angles from the last identified pivot:
        //    1×1 (45°): price moves same as time
        //    2×1:       price moves twice as fast as time
        //    1×2:       price moves half as fast as time
        //  Returns 1 if current price is near a Gann band that agrees
        //  with the current trend direction, else 0.
        // ══════════════════════════════════════════════════════════════
        private void UpdateGannPivot()
        {
            if (!InpEnableGann) return;

            int lookback = InpGannPivotLookback;
            if (Bars.Count < lookback + 2) return;

            // Find the most recent significant pivot (highest high or lowest low)
            double maxHigh = double.MinValue;
            double minLow  = double.MaxValue;
            int    maxIdx  = 1;
            int    minIdx  = 1;

            for (int i = 1; i <= lookback; i++)
            {
                double h = Bars.HighPrices.Last(i);
                double l = Bars.LowPrices.Last(i);
                if (h > maxHigh) { maxHigh = h; maxIdx = i; }
                if (l < minLow)  { minLow  = l; minIdx = i; }
            }

            // Pick the more recent pivot
            if (maxIdx <= minIdx)
            {
                _gannPivotPrice  = maxHigh;
                _gannPivotBar    = maxIdx;
                _gannPivotIsHigh = true;
            }
            else
            {
                _gannPivotPrice  = minLow;
                _gannPivotBar    = minIdx;
                _gannPivotIsHigh = false;
            }
        }

        private int GetGannScore(double currentPrice, TrendDir dir)
        {
            if (!InpEnableGann || _gannPivotPrice <= 0) return 0;

            double scale     = InpGannPricePerUnit;
            double timeDelta = _gannPivotBar; // bars elapsed since pivot

            // Project three angles from the pivot
            double[] angles  = { 1.0, 2.0, 0.5 }; // price per unit (1×1, 2×1, 1×2)
            foreach (double angle in angles)
            {
                double priceMove = angle * scale * timeDelta;
                double bandUp    = _gannPivotPrice + priceMove;
                double bandDown  = _gannPivotPrice - priceMove;

                // Check if price is near an angle band that aligns with trend
                bool nearUp   = Math.Abs(currentPrice - bandUp)   <= InpGannTolerance;
                bool nearDown = Math.Abs(currentPrice - bandDown)  <= InpGannTolerance;

                // For a buy, price near a rising angle from a low = supportive
                // For a sell, price near a falling angle from a high = supportive
                if (!_gannPivotIsHigh && nearUp   && dir == TrendDir.Buy)  return 1;
                if (_gannPivotIsHigh  && nearDown && dir == TrendDir.Sell) return 1;
            }
            return 0;
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 6 — SIGNAL SCORE ENGINE
        //  Maximum possible score = 8
        //    MA direction confirmed  : +2
        //    RSI favourable          : +1
        //    ATR in range            : +1
        //    Fibonacci zone (61.8%)  : +2   (other levels: +1)
        //    Gann angle aligned      : +1
        //    Session / overlap bonus : +1
        // ══════════════════════════════════════════════════════════════
        private int ComputeSignalScore(double currentPrice, TrendDir dir, out string scoreBreakdown)
        {
            int score = 0;
            scoreBreakdown = "";

            // MA direction: award 2 if both major and minor slopes agree with dir
            bool majorAgrees = (dir == TrendDir.Buy  && _majorSlope > 0) ||
                               (dir == TrendDir.Sell && _majorSlope < 0);
            bool minorAgrees = (dir == TrendDir.Buy  && _minorSlope > 0) ||
                               (dir == TrendDir.Sell && _minorSlope < 0);
            int maScore = (majorAgrees ? 1 : 0) + (minorAgrees ? 1 : 0);
            score += maScore;
            scoreBreakdown += $"MA={maScore}";

            // RSI
            bool rsiOk = IsRSIFavourable(dir);
            int rsiScore = rsiOk ? 1 : 0;
            score += rsiScore;
            scoreBreakdown += $" RSI={rsiScore}";

            // ATR
            double atrVal;
            bool atrOk = IsATRInRange(out atrVal);
            int atrScore = atrOk ? 1 : 0;
            score += atrScore;
            scoreBreakdown += $" ATR={atrScore}({atrVal:F3})";

            // Fibonacci
            int fibScore = GetFibScore(currentPrice);
            score += fibScore;
            scoreBreakdown += $" Fib={fibScore}";

            // Gann
            int gannScore = GetGannScore(currentPrice, dir);
            score += gannScore;
            scoreBreakdown += $" Gann={gannScore}";

            // Session overlap bonus
            bool inOverlap = IsLondonNYOverlap();
            int sessionScore = (inOverlap && InpSessionOverlapBonus > 0) ? InpSessionOverlapBonus : 0;
            if (sessionScore > 1) sessionScore = 1; // cap at 1
            score += sessionScore;
            scoreBreakdown += $" Session={sessionScore}";

            scoreBreakdown += $" | TOTAL={score}/{8}";
            return score;
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 7 — ATR-ADAPTIVE SL/TP
        // ══════════════════════════════════════════════════════════════
        private double GetCurrentATR()
        {
            if (_atrIndicator == null || _atrIndicator.Result.Count < 2) return 0;
            double v = _atrIndicator.Result.Last(1);
            return (double.IsNaN(v) || v <= 0) ? 0 : v;
        }

        /// <summary>
        /// Calculates SL/TP distances in pips based on ATR, then converts to pips.
        /// Returns (slPips, tpPips). Returns (0,0) if ATR not available.
        /// </summary>
        private (double slPips, double tpPips) GetATRSLTP()
        {
            double atr = GetCurrentATR();
            if (atr <= 0) return (0, 0);

            double slPips = (atr * InpATRSLMultiplier) / Symbol.PipSize;
            double tpPips = (atr * InpATRTPMultiplier) / Symbol.PipSize;
            return (slPips, tpPips);
        }

        // ══════════════════════════════════════════════════════════════
        //  LAYER 7 — TRAILING STOP + BREAK-EVEN (called in OnTick)
        // ══════════════════════════════════════════════════════════════
        private void ManageOpenPositions()
        {
            if (!InpEnableATRSLTP) return;

            double atr = GetCurrentATR();
            if (atr <= 0) return;

            double beDistance     = InpBEATRTrigger  * atr;
            double trailingStep   = InpTrailingATRStep * atr;

            foreach (var pos in Positions.FindAll(InpLabel, SymbolName))
            {
                if (pos.TradeType == TradeType.Buy)
                {
                    double bid = Symbol.Bid;

                    // Break-even
                    if (InpEnableBreakEven && pos.StopLoss.HasValue)
                    {
                        if (bid >= pos.EntryPrice + beDistance &&
                            pos.StopLoss.Value < pos.EntryPrice)
                        {
                            ModifyPosition(pos, pos.EntryPrice, pos.TakeProfit);
                        }
                    }

                    // Trailing
                    if (InpEnableTrailing)
                    {
                        double newSL = bid - trailingStep;
                        if (!pos.StopLoss.HasValue || newSL > pos.StopLoss.Value)
                            ModifyPosition(pos, newSL, pos.TakeProfit);
                    }
                }
                else // Sell
                {
                    double ask = Symbol.Ask;

                    if (InpEnableBreakEven && pos.StopLoss.HasValue)
                    {
                        if (ask <= pos.EntryPrice - beDistance &&
                            pos.StopLoss.Value > pos.EntryPrice)
                        {
                            ModifyPosition(pos, pos.EntryPrice, pos.TakeProfit);
                        }
                    }

                    if (InpEnableTrailing)
                    {
                        double newSL = ask + trailingStep;
                        if (!pos.StopLoss.HasValue || newSL < pos.StopLoss.Value)
                            ModifyPosition(pos, newSL, pos.TakeProfit);
                    }
                }
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  OnBar
        // ══════════════════════════════════════════════════════════════
        protected override void OnBar()
        {
            int prevIdx = Bars.Count - 2;
            if (prevIdx < 1) return;

            _prevBarHigh = Bars.HighPrices[prevIdx];
            _prevBarLow  = Bars.LowPrices[prevIdx];

            UpdateKalmanBuffers();
            UpdateMASlopes();
            UpdateGannPivot();

            _diagBarCount++;
            if (InpDiagLog && _diagBarCount % InpDiagEveryN == 0)
                PrintDiagnostics();

            double sweepPrice;
            if (_majorSlope > 0.0)      sweepPrice = _prevBarHigh;
            else if (_majorSlope < 0.0) sweepPrice = _prevBarLow;
            else                        sweepPrice = (_prevBarHigh + _prevBarLow) * 0.5;

            int holdN = InpEnableHold ? Math.Max(1, InpHoldCount) : 1;
            ProcessPrice(sweepPrice, holdN, 1);
        }

        // ══════════════════════════════════════════════════════════════
        //  OnTick
        // ══════════════════════════════════════════════════════════════
        protected override void OnTick()
        {
            double bid = Symbol.Bid;
            double ask = Symbol.Ask;
            if (bid <= 0 || ask <= 0) return;

            double calc = (bid + ask) * 0.5;
            int holdN = InpEnableHold ? Math.Max(1, InpHoldCount) : 1;

            UpdateMASlopes();
            ProcessPrice(calc, holdN, -1);

            // Manage trailing / break-even on every tick
            ManageOpenPositions();
        }

        // ══════════════════════════════════════════════════════════════
        //  DIAGNOSTIC LOG
        // ══════════════════════════════════════════════════════════════
        private void PrintDiagnostics()
        {
            ZoneState majorZone = ClassifySlope(_majorSlope, InpMajorOuterZone, InpMajorInnerZone);
            ZoneState minorZone = ClassifySlope(_minorSlope, InpMinorOuterZone, InpMinorInnerZone);

            TrendDir majorDir = _majorSlope > 0 ? TrendDir.Buy
                              : _majorSlope < 0 ? TrendDir.Sell
                              : TrendDir.None;

            int mainPositions = Positions.FindAll(InpLabel,     SymbolName).Length;
            int corrPositions = Positions.FindAll(InpCorrLabel, SymbolName).Length;

            double rsiVal = (_rsiIndicator.Result.Count > 1) ? _rsiIndicator.Result.Last(1) : 0;
            double atrVal = GetCurrentATR();

            bool timeOk    = IsTimeAllowed();
            bool sessionOk = IsSessionAllowed();
            bool overlap   = IsLondonNYOverlap();
            int  fibScore  = GetFibScore(Symbol.Bid);
            int  gannScore = GetGannScore(Symbol.Bid, majorDir);

            string scoreBreakdown;
            int totalScore = ComputeSignalScore(Symbol.Bid, majorDir, out scoreBreakdown);

            Print($"[DIAG Bar#{_diagBarCount}] " +
                  $"MajorSlope={_majorSlope:F5} Zone={majorZone} | " +
                  $"BotTrend={_trend} | " +
                  $"Hour={Server.Time.Hour} TimeOk={timeOk} Overlap={overlap} | " +
                  $"RSI={rsiVal:F1} ATR={atrVal:F4} | " +
                  $"Fib={fibScore} Gann={gannScore} | " +
                  $"Score={scoreBreakdown} | " +
                  $"MainPos={mainPositions} CorrPos={corrPositions} | " +
                  $"Bid={Symbol.Bid:F5}");
        }

        // ══════════════════════════════════════════════════════════════
        //  KALMAN BUFFER
        // ══════════════════════════════════════════════════════════════
        private void BuildKalmanBuffer(List<double> buf, KalmanState ks,
                                        DataSeries src, double Q, double R)
        {
            buf.Clear();
            int total = Math.Min(src.Count, 512);
            if (total < 2) return;

            var tmp   = new List<double>(total);
            var tmpKs = new KalmanState { P = ks.P };

            for (int i = total - 1; i >= 0; i--)
            {
                int historicalIdx = src.Count - 1 - i;
                double raw = src[historicalIdx];
                if (double.IsNaN(raw) || raw <= 0)
                    raw = tmp.Count > 0 ? tmp[tmp.Count - 1] : 0;
                tmp.Add(tmpKs.Update(raw, Q, R));
            }
            tmp.Reverse();
            buf.AddRange(tmp);

            ks.X = tmpKs.X; ks.P = tmpKs.P; ks.Initialized = tmpKs.Initialized;
        }

        private void UpdateKalmanBuffers()
        {
            if (InpMajorKalmanEnable && Bars.Count > 0)
            {
                double raw = _majorSrc.LastValue;
                if (!double.IsNaN(raw) && raw > 0)
                {
                    double s = _kalmanMajor.Update(raw, InpMajorKalmanQ, InpMajorKalmanR);
                    _kalmanBufMajor.Insert(0, s);
                    if (_kalmanBufMajor.Count > 512) _kalmanBufMajor.RemoveAt(512);
                }
            }
            if (InpMinorKalmanEnable && Bars.Count > 0)
            {
                double raw = _minorSrc.LastValue;
                if (!double.IsNaN(raw) && raw > 0)
                {
                    double s = _kalmanMinor.Update(raw, InpMinorKalmanQ, InpMinorKalmanR);
                    _kalmanBufMinor.Insert(0, s);
                    if (_kalmanBufMinor.Count > 512) _kalmanBufMinor.RemoveAt(512);
                }
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  MA SLOPE CALCULATION (unchanged from v2.0)
        // ══════════════════════════════════════════════════════════════
        private double CalcMASlopeRaw(MovingAverage ma, bool syncBarClose)
        {
            int baseShift = syncBarClose ? 1 : 0;
            int prevShift = baseShift + 1;
            if (ma.Result.Count < prevShift + 1) return 0.0;
            double maCur  = ma.Result.Last(baseShift);
            double maPrev = ma.Result.Last(prevShift);
            if (double.IsNaN(maCur) || double.IsNaN(maPrev)) return 0.0;
            return maCur - maPrev;
        }

        private double CalcKalmanMASlope(List<double> buf, int period,
                                          MovingAverageType maType, bool syncBarClose)
        {
            int baseShift = syncBarClose ? 1 : 0;
            int prevShift = baseShift + 1;
            if (buf.Count < period + prevShift + 1) return 0.0;
            double maCur  = CalcMAFromBuffer(buf, baseShift, period, maType);
            double maPrev = CalcMAFromBuffer(buf, prevShift, period, maType);
            if (double.IsNaN(maCur) || double.IsNaN(maPrev)) return 0.0;
            return maCur - maPrev;
        }

        private double CalcMAFromBuffer(List<double> buf, int start, int period,
                                         MovingAverageType maType)
        {
            if (buf.Count < start + period) return double.NaN;
            var window = buf.Skip(start).Take(period).ToList();
            switch (maType)
            {
                case MovingAverageType.Simple:
                    return window.Average();
                case MovingAverageType.Exponential:
                {
                    double k = 2.0 / (period + 1.0);
                    double ema = window[period - 1];
                    for (int i = period - 2; i >= 0; i--)
                        ema = window[i] * k + ema * (1.0 - k);
                    return ema;
                }
                case MovingAverageType.Weighted:
                {
                    double wSum = 0, wTotal = 0;
                    for (int i = 0; i < period; i++)
                    { double w = period - i; wSum += window[i] * w; wTotal += w; }
                    return wTotal > 0 ? wSum / wTotal : double.NaN;
                }
                default: return window.Average();
            }
        }

        private void UpdateMASlopes()
        {
            _majorSlope = InpMajorKalmanEnable
                ? CalcKalmanMASlope(_kalmanBufMajor, InpMajorMAPeriod, InpMajorMAType, InpMajorSyncBarClose)
                : CalcMASlopeRaw(_maMajor, InpMajorSyncBarClose);

            _minorSlope = InpMinorKalmanEnable
                ? CalcKalmanMASlope(_kalmanBufMinor, InpMinorMAPeriod, InpMinorMAType, InpMinorSyncBarClose)
                : CalcMASlopeRaw(_maMinor, InpMinorSyncBarClose);
        }

        // ══════════════════════════════════════════════════════════════
        //  ZONE CLASSIFIER (unchanged from v2.0)
        // ══════════════════════════════════════════════════════════════
        private ZoneState ClassifySlope(double slope, double outerZone, double innerZone)
        {
            if (outerZone <= 0.0 && innerZone <= 0.0) return ZoneState.Active;
            double absSlope = Math.Abs(slope);
            double effOuter = Math.Max(outerZone, innerZone);
            double effInner = Math.Min(outerZone, innerZone);
            if (absSlope <= effInner) return ZoneState.Close;
            if (absSlope <= effOuter) return ZoneState.Hold;
            return ZoneState.Active;
        }

        // ══════════════════════════════════════════════════════════════
        //  POSITION MANAGEMENT
        // ══════════════════════════════════════════════════════════════
        private void CloseAllByLabel(string label)
        {
            foreach (var pos in Positions.FindAll(label, SymbolName).ToList())
                ClosePosition(pos);
        }

        private void CloseOldestToCount(string label, int keepCount)
        {
            var positions = Positions.FindAll(label, SymbolName)
                                     .OrderBy(p => p.EntryTime).ToList();
            while (positions.Count > keepCount)
            { ClosePosition(positions[0]); positions.RemoveAt(0); }
        }

        private void OpenPosition(TrendDir dir, double lots, string label,
                                   bool isCorrection = false)
        {
            if (dir == TrendDir.None) return;

            TradeType tt     = dir == TrendDir.Buy ? TradeType.Buy : TradeType.Sell;
            double    volume = Symbol.QuantityToVolumeInUnits(lots);

            double? sl = null;
            double? tp = null;

            if (InpEnableATRSLTP && !isCorrection)
            {
                // ATR-adaptive SL/TP for main positions
                var (slPips, tpPips) = GetATRSLTP();
                if (slPips > 0) sl = slPips;
                if (tpPips > 0) tp = tpPips;
            }
            else
            {
                // Legacy fixed-pip SL/TP
                sl = isCorrection
                    ? (InpCorrEnableSL && InpCorrSLPips > 0 ? (double?)InpCorrSLPips : null)
                    : (InpEnableSL     && InpSLPips     > 0 ? (double?)InpSLPips     : null);
                tp = isCorrection
                    ? (InpCorrEnableTP && InpCorrTPPips > 0 ? (double?)InpCorrTPPips : null)
                    : (InpEnableTP     && InpTPPips     > 0 ? (double?)InpTPPips     : null);
            }

            var result = ExecuteMarketOrder(tt, SymbolName, volume, label, sl, tp);
            if (InpDiagLog && result.IsSuccessful)
                Print($"[TRADE] Open {dir} {lots} lots @ {result.Position.EntryPrice:F5} SL={sl} TP={tp} label={label}");
            else if (InpDiagLog && !result.IsSuccessful)
                Print($"[TRADE] FAILED Open {dir}: {result.Error}");
        }

        // ══════════════════════════════════════════════════════════════
        //  CORRECTION FEATURE (unchanged from v2.0)
        // ══════════════════════════════════════════════════════════════
        private void ResetCorrectionState()
        {
            _corrActive = false;
            _corrDir    = TrendDir.None;
            _corrLevel  = 0.0;
        }

        private void RunCorrectionFeature(double calcPrice, TrendDir trend, bool allowNewOpen)
        {
            if (!InpEnableCorrection || InpCorrectionStepBlow <= 0) return;

            ZoneState minorZone = ClassifySlope(_minorSlope, InpMinorOuterZone, InpMinorInnerZone);

            if (minorZone == ZoneState.Close)
            {
                CloseAllByLabel(InpCorrLabel);
                ResetCorrectionState();
                return;
            }

            TrendDir minorDir = _minorSlope > 0 ? TrendDir.Buy
                              : _minorSlope < 0 ? TrendDir.Sell
                              : TrendDir.None;

            bool canOpen = allowNewOpen && (minorZone == ZoneState.Active);
            bool activationHit = (minorDir != TrendDir.None &&
                                  trend    != TrendDir.None &&
                                  minorDir != trend);

            if (_corrActive && !activationHit)
            {
                CloseAllByLabel(InpCorrLabel);
                ResetCorrectionState();
                return;
            }

            if (!_corrActive)
            {
                if (!activationHit || !canOpen) return;
                _corrActive = true;
                _corrDir    = minorDir;
                _corrLevel  = calcPrice;
                CloseAllByLabel(InpCorrLabel);
                OpenPosition(_corrDir, InpCorrectionLotSize, InpCorrLabel, true);
                return;
            }

            if (minorDir != TrendDir.None && minorDir != _corrDir)
            {
                if (!canOpen) return;
                _corrDir   = minorDir;
                _corrLevel = calcPrice;
                CloseAllByLabel(InpCorrLabel);
                OpenPosition(_corrDir, InpCorrectionLotSize, InpCorrLabel, true);
                return;
            }

            while (true)
            {
                bool step = (_corrDir == TrendDir.Sell && calcPrice <= _corrLevel - InpCorrectionStepBlow)
                          ||(_corrDir == TrendDir.Buy  && calcPrice >= _corrLevel + InpCorrectionStepBlow);
                if (!step) break;
                if (_corrDir == TrendDir.Sell) _corrLevel -= InpCorrectionStepBlow;
                else                           _corrLevel += InpCorrectionStepBlow;
                if (!canOpen) break;
                CloseAllByLabel(InpCorrLabel);
                OpenPosition(_corrDir, InpCorrectionLotSize, InpCorrLabel, true);
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  PROCESS PRICE — core logic (v3.0: time gate + score gate added)
        // ══════════════════════════════════════════════════════════════
        private void ProcessPrice(double sweepPrice, int holdN, int maxSteps)
        {
            UpdateMASlopes();

            ZoneState majorZone = ClassifySlope(_majorSlope, InpMajorOuterZone, InpMajorInnerZone);

            TrendDir desiredTrend = _majorSlope > 0 ? TrendDir.Buy
                                  : _majorSlope < 0 ? TrendDir.Sell
                                  : TrendDir.None;

            // ── TIME GATE: block new entries outside allowed hours/sessions ──
            bool timeAllowed = IsTimeAllowed();

            // ── REVERSAL CHECK (fires regardless of time gate) ──────────────
            bool reversalDetected = (desiredTrend != TrendDir.None &&
                                     _trend       != TrendDir.None &&
                                     desiredTrend != _trend);

            if (reversalDetected)
            {
                if (InpDiagLog)
                    Print($"[REVERSAL] MA flipped {_trend} → {desiredTrend} | " +
                          $"MajorSlope={_majorSlope:F5} Zone={majorZone}");

                CloseAllByLabel(InpLabel);
                CloseAllByLabel(InpCorrLabel);
                ResetCorrectionState();
                _trend     = desiredTrend;
                _lastLevel = sweepPrice;

                // New entry only if zone allows AND time is allowed AND score is sufficient
                if (majorZone == ZoneState.Active && timeAllowed)
                {
                    string breakdown;
                    int score = ComputeSignalScore(sweepPrice, desiredTrend, out breakdown);

                    if (score >= InpMinEntryScore || InpMinEntryScore == 0)
                    {
                        OpenPosition(_trend, InpLotSize, InpLabel, false);
                        if (InpDiagLog) Print($"[REVERSAL] Entry opened. {breakdown}");
                    }
                    else if (InpDiagLog)
                        Print($"[REVERSAL] Entry skipped — score too low. {breakdown}");
                }
                else if (InpDiagLog)
                    Print($"[REVERSAL] Entry skipped — zone={majorZone} timeOk={timeAllowed}");

                _lastMajorDir = desiredTrend;
                return;
            }

            // ── ZONE_CLOSE: flatten everything ────────────────────────────
            if (majorZone == ZoneState.Close)
            {
                if (_trend != TrendDir.None || Positions.FindAll(InpLabel, SymbolName).Length > 0)
                {
                    if (InpDiagLog)
                        Print($"[ZONE_CLOSE] Slope={_majorSlope:F5} ≤ InnerZone → closing all");
                    CloseAllByLabel(InpLabel);
                    CloseAllByLabel(InpCorrLabel);
                    ResetCorrectionState();
                    _trend     = TrendDir.None;
                    _lastLevel = 0.0;
                }
                return;
            }

            // ── ZONE_HOLD: hold existing, no new opens ─────────────────────
            if (majorZone == ZoneState.Hold)
            {
                RunCorrectionFeature(sweepPrice, _trend, false);
                return;
            }

            // ── ZONE_ACTIVE: full trading logic ───────────────────────────
            if (desiredTrend == TrendDir.None) return;

            // First activation (bot just started, no trend yet)
            if (_trend == TrendDir.None)
            {
                if (!timeAllowed)
                {
                    if (InpDiagLog) Print($"[INIT] Skipping first activation — time not allowed");
                    return;
                }

                string breakdown;
                int score = ComputeSignalScore(sweepPrice, desiredTrend, out breakdown);

                if (score < InpMinEntryScore && InpMinEntryScore > 0)
                {
                    if (InpDiagLog) Print($"[INIT] Skipping first activation — low score. {breakdown}");
                    return;
                }

                _trend     = desiredTrend;
                _lastLevel = sweepPrice;
                OpenPosition(_trend, InpLotSize, InpLabel, false);
                if (InpDiagLog) Print($"[INIT] First entry opened. {breakdown}");
                _lastMajorDir = desiredTrend;
                return;
            }

            if (_lastLevel == 0.0)
                _lastLevel = sweepPrice;

            // ── Continuation ladder ───────────────────────────────────────
            bool mainLevelChanged = false;
            int  stepsD = 0;

            while (true)
            {
                bool stepFormed = (_trend == TrendDir.Buy  && sweepPrice >= _lastLevel + InpContinuationBlow)
                               || (_trend == TrendDir.Sell && sweepPrice <= _lastLevel - InpContinuationBlow);
                if (!stepFormed) break;

                if (_trend == TrendDir.Buy)  _lastLevel += InpContinuationBlow;
                else                         _lastLevel -= InpContinuationBlow;
                mainLevelChanged = true;

                // Time gate and score gate for continuation entries
                bool canContinue = timeAllowed;
                if (canContinue && InpMinEntryScore > 0)
                {
                    string breakdown;
                    int score = ComputeSignalScore(sweepPrice, _trend, out breakdown);
                    canContinue = (score >= InpMinEntryScore);
                    if (!canContinue && InpDiagLog)
                        Print($"[CONT] Ladder step skipped — low score. {breakdown}");
                }

                if (canContinue)
                {
                    if (!InpEnableHold)
                    {
                        CloseAllByLabel(InpLabel);
                        OpenPosition(_trend, InpLotSize, InpLabel, false);
                    }
                    else
                    {
                        CloseOldestToCount(InpLabel, Math.Max(0, holdN - 1));
                        OpenPosition(_trend, InpLotSize, InpLabel, false);
                    }
                }

                stepsD++;
                if (maxSteps > 0 && stepsD >= maxSteps) break;
            }

            if (mainLevelChanged)
            {
                CloseAllByLabel(InpCorrLabel);
                ResetCorrectionState();
            }

            RunCorrectionFeature(sweepPrice, _trend, timeAllowed);
            _lastMajorDir = desiredTrend;
        }

        // ══════════════════════════════════════════════════════════════
        //  CHART CONTEXT DETECTION (unchanged from v2.0)
        // ══════════════════════════════════════════════════════════════
        private string DetectChartContext()
        {
            string tfName = TimeFrame.Name.ToLowerInvariant();
            string chartType, frameDetail;

            if (tfName.StartsWith("renko"))
            {
                chartType   = "Renko";
                string b    = tfName.Replace("renko", "").Trim();
                frameDetail = b.Length > 0 ? $"Brick={b}pts" : "Brick=(default)";
            }
            else if (tfName.StartsWith("range"))
            {
                chartType   = "Range Bars";
                string r    = tfName.Replace("range", "").Trim();
                frameDetail = r.Length > 0 ? $"Range={r}pts" : "Range=(default)";
            }
            else if (tfName.StartsWith("heikin") || tfName.StartsWith("ha"))
            {
                chartType   = "Heikin Ashi";
                frameDetail = $"TF={TimeFrame.ShortName}";
            }
            else if (tfName.StartsWith("tick") || tfName == "t1")
            {
                chartType   = "Tick";
                frameDetail = "1 tick = 1 bar";
            }
            else
            {
                chartType   = "Standard";
                frameDetail = $"TF={TimeFrame.ShortName}";
            }

            return $"ChartType={chartType} {frameDetail} | Bars={Bars.Count}";
        }

        protected override void OnStop()
        {
            Print("JSP_VX v3.0 Enhanced | Stopped.");
        }
    }
}