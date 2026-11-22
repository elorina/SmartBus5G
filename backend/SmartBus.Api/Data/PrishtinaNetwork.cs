using SmartBus.Api.Models;

namespace SmartBus.Api.Data;

/// <summary>
/// Të dhëna demonstruese për rrjetin urban të Prishtinës.
/// Koordinatat e stacioneve janë të përafërta; linjat janë të modeluara për demonstrim
/// (frekuencat ndjekin punimin: linja 4 Mat → Gërmi çdo 5 min, të tjerat 10–30 min).
/// Për prodhim, këto zëvendësohen me GTFS / orarin zyrtar të operatorit.
/// </summary>
public static class PrishtinaNetwork
{
    public static readonly IReadOnlyList<Station> Stations =
    [
        new("S01", "Stacioni i Autobusëve", 42.6455, 21.1400),
        new("S02", "Kalabria (UBT)", 42.6445, 21.1475),
        new("S03", "Lakrishte", 42.6470, 21.1555),
        new("S04", "QKUK – Spitali", 42.6505, 21.1600),
        new("S05", "Dardania", 42.6540, 21.1525),
        new("S06", "Ulpiana", 42.6560, 21.1590),
        new("S07", "Universiteti", 42.6580, 21.1630),
        new("S08", "Sheshi Nëna Terezë", 42.6605, 21.1625),
        new("S09", "Sheshi Skënderbeu", 42.6635, 21.1640),
        new("S10", "Pallati i Rinisë", 42.6585, 21.1575),
        new("S11", "Arbëria", 42.6650, 21.1505),
        new("S12", "Tophane", 42.6680, 21.1665),
        new("S13", "Kodra e Trimave", 42.6700, 21.1720),
        new("S14", "Kodra e Diellit", 42.6640, 21.1790),
        new("S15", "Bregu i Diellit", 42.6575, 21.1730),
        new("S16", "Mati 1", 42.6530, 21.1810),
        new("S17", "Rruga B", 42.6600, 21.1880),
        new("S18", "Gërmia", 42.6705, 21.1970),
        new("S19", "Veternik", 42.6375, 21.1500),
        new("S20", "Emshir", 42.6320, 21.1600),
        new("S21", "Hajvali", 42.6190, 21.1790),
        new("S22", "Bulevardi Bill Clinton", 42.6520, 21.1460),
        new("S23", "Qafa", 42.6620, 21.1690),
        new("S24", "Stadiumi Fadil Vokrri", 42.6630, 21.1560),
    ];

    public static readonly IReadOnlyList<BusLine> Lines =
    [
        new("L1", "1", "Stacioni i Autobusëve", "Kodra e Diellit", "#2563eb", 10, 18, 80,
            ["S01", "S22", "S05", "S10", "S08", "S23", "S15", "S14"]),
        new("L2", "2", "Veternik", "Tophane", "#16a34a", 15, 18, 80,
            ["S19", "S03", "S04", "S06", "S07", "S08", "S09", "S12"]),
        new("L3", "3", "Emshir", "Arbëria", "#9333ea", 12, 18, 80,
            ["S20", "S03", "S05", "S24", "S11"]),
        new("L4", "4", "Mati 1", "Gërmia", "#e11d48", 5, 18, 100,
            ["S16", "S15", "S23", "S09", "S12", "S13", "S18"]),
        new("L5", "5", "Hajvali", "Sheshi Skënderbeu", "#ea580c", 20, 20, 80,
            ["S21", "S16", "S15", "S07", "S08", "S09"]),
        new("L6", "6", "Kalabria (UBT)", "Rruga B", "#0891b2", 30, 18, 80,
            ["S02", "S22", "S03", "S04", "S06", "S15", "S16", "S17"]),
    ];

    /// <summary>Orari i shërbimit: 06:00 – 00:00 (sipas punimit).</summary>
    public static readonly TimeOnly ServiceStart = new(6, 0);
    public static readonly TimeOnly ServiceEnd = new(23, 59);
}
