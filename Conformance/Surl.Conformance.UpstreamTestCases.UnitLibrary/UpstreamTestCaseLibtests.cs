namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The upstream test cases played with a libtest program (ADR-0174 decisions 3 and 5), and how
/// the program's name is read from a case.
/// </summary>
public static class UpstreamTestCaseLibtests
{
    /// <summary>The file name of the one multi-program binary curl 8.21.0 links every libtest into.</summary>
    public const string ProgramFileName = UpstreamCurlLocator.LibtestProgramFileName;

    /// <summary>
    /// Gets the cases the runner admits so far: stages 1 and 2 of ADR-0174 decision 5. Stage 1 is
    /// 2402, 2404, 2407 (which runs <c>lib2405</c>) and 2502; stage 2 is every imported libtest case
    /// whose <c>&lt;server&gt;</c> lines name only <c>http</c> and <c>https</c>. Stage 3 is not yet
    /// admitted. Every other libtest case keeps skip reason <c>libtest</c>.
    /// </summary>
    public static IReadOnlySet<int> AdmittedNumbers { get; } = new HashSet<int>
    {
        500, 506, 507, 508, 510, 512, 513, 514, 515, 516, 518, 519, 522, 523, 528, 530, 535, 536, 537, 540,
        544, 545, 547, 548, 549, 550, 551, 552, 553, 554, 555, 556, 559, 560, 561, 565, 566, 573, 578, 579,
        580, 581, 584, 585, 587, 589, 590, 598, 599, 643, 645, 650, 651, 653, 654, 655, 658, 659, 666, 667,
        668, 670, 671, 672, 673, 674, 676, 694, 695, 696, 757, 1156, 1485, 1500, 1502, 1503, 1504, 1505,
        1506, 1510, 1511, 1512, 1513, 1514, 1515, 1516, 1517, 1518, 1519, 1522, 1523, 1531, 1532, 1533,
        1534, 1535, 1536, 1539, 1540, 1541, 1542, 1543, 1545, 1549, 1551, 1554, 1555, 1556, 1565, 1567,
        1568, 1571, 1572, 1573, 1574, 1575, 1576, 1577, 1578, 1579, 1580, 1581, 1582, 1587, 1588, 1591,
        1593, 1594, 1595, 1596, 1598, 1648, 1649, 1662, 1686, 1901, 1903, 1905, 1906, 1907, 1908, 1910,
        1919, 1920, 1933, 1934, 1935, 1936, 1937, 1938, 1940, 1942, 1943, 1944, 1946, 1947, 1948, 1955,
        1956, 1957, 1958, 1959, 1960, 1964, 1970, 1971, 1972, 1973, 1974, 1975, 1977, 1978, 2023, 2024,
        2025, 2026, 2027, 2028, 2029, 2030, 2031, 2032, 2082, 2084, 2085, 2301, 2302, 2303, 2304, 2306,
        2308, 2309, 2402, 2404, 2405, 2407, 2412, 2502, 2504, 2505, 2506, 2700, 2701, 2702, 2703, 2704,
        2705, 2706, 2707, 2708, 2709, 2710, 2711, 2712, 2713, 2714, 2715, 2716, 2717, 2718, 2719, 2720,
        2721, 2722, 2723, 3010, 3025, 3033, 3034, 3101, 3102, 3103, 3104, 3207, 3208,
    };

    /// <summary>
    /// Reads the libtest program name a case runs: its <c>&lt;tool&gt;</c> with <c>%TESTNUMBER</c>
    /// replaced by <paramref name="number"/>, so <c>lib%TESTNUMBER</c> in test 2402 is <c>lib2402</c>.
    /// </summary>
    /// <param name="testCase">The parsed case.</param>
    /// <param name="number">The case's number.</param>
    /// <returns>The program name, or an empty string when the case names no tool.</returns>
    public static string ProgramName(UpstreamTestCase testCase, int number)
    {
        ArgumentNullException.ThrowIfNull(testCase);

        var tool = (testCase.FindPart("client", "tool")?.Lines ?? [])
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0) ?? string.Empty;

        return tool.Replace("%TESTNUMBER", number.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
