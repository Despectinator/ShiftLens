using System.Globalization;
using System.Text;
using ShiftLens.Services.Interfaces;

namespace ShiftLens.Services;

public sealed class SampleDataService : ISampleDataService
{
    public Task<(byte[] BaselineCsv, byte[] IncomingCsv)> GenerateDemoDatasetsAsync(CancellationToken cancellationToken = default)
    {
        var rng = new Random(42026);
        var baselineBytes = GenerateBaselineCsv(rng, count: 750, cancellationToken);
        var incomingBytes = GenerateIncomingCsv(rng, count: 820, cancellationToken);
        return Task.FromResult((baselineBytes, incomingBytes));
    }

    private static byte[] GenerateBaselineCsv(Random rng, int count, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder(count * 96);
        sb.AppendLine("transaction_id,transaction_amount,customer_age,payment_method,transaction_status,region,transaction_date");

        var startDate = new DateTime(2026, 7, 1);

        for (int i = 1; i <= count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string txId = $"TXN-B{i:D5}";
            double amount = Math.Round(Math.Clamp(SampleNormal(rng, 68.0, 26.0), 5.0, 260.0), 2);
            string ageStr = rng.NextDouble() < 0.015
                ? ""
                : Math.Clamp((int)Math.Round(SampleNormal(rng, 36.0, 10.5)), 18, 80).ToString(CultureInfo.InvariantCulture);

            string payment = SampleWeighted(rng,
                ("card", 0.56),
                ("bank_transfer", 0.24),
                ("paypal", 0.16),
                ("cash_on_delivery", 0.04));

            string status = SampleWeighted(rng,
                ("completed", 0.84),
                ("pending", 0.09),
                ("failed", 0.05),
                ("refunded", 0.02));

            string region = SampleWeighted(rng,
                ("North America", 0.44),
                ("Europe", 0.30),
                ("APAC", 0.18),
                ("LATAM", 0.08));

            string txDate = startDate.AddDays(rng.Next(0, 31)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            sb.AppendLine($"{txId},{amount.ToString("F2", CultureInfo.InvariantCulture)},{ageStr},{payment},{status},{region},{txDate}");
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static byte[] GenerateIncomingCsv(Random rng, int count, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder(count * 96);
        sb.AppendLine("transaction_id,transaction_amount,customer_age,payment_method,transaction_status,region,transaction_date");

        var startDate = new DateTime(2026, 10, 1);

        for (int i = 1; i <= count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string txId = $"TXN-I{i:D5}";

            double amount = rng.NextDouble() < 0.48
                ? SampleNormal(rng, 165.0, 52.0)
                : SampleNormal(rng, 82.0, 28.0);
            amount = Math.Round(Math.Clamp(amount, 8.0, 480.0), 2);

            string ageStr = rng.NextDouble() < 0.125
                ? ""
                : Math.Clamp((int)Math.Round(SampleNormal(rng, 34.5, 11.0)), 18, 80).ToString(CultureInfo.InvariantCulture);

            string payment = SampleWeighted(rng,
                ("card", 0.41),
                ("digital_wallet", 0.24),
                ("bank_transfer", 0.19),
                ("paypal", 0.13),
                ("cash_on_delivery", 0.03));

            string status = SampleWeighted(rng,
                ("completed", 0.66),
                ("pending", 0.19),
                ("failed", 0.11),
                ("refunded", 0.04));

            string region = SampleWeighted(rng,
                ("North America", 0.27),
                ("Europe", 0.23),
                ("APAC", 0.41),
                ("LATAM", 0.09));

            string txDate = startDate.AddDays(rng.Next(0, 31)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            sb.AppendLine($"{txId},{amount.ToString("F2", CultureInfo.InvariantCulture)},{ageStr},{payment},{status},{region},{txDate}");
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static double SampleNormal(Random rng, double mean, double stdDev)
    {
        double u1 = 1.0 - rng.NextDouble();
        double u2 = 1.0 - rng.NextDouble();
        double randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
        return mean + stdDev * randStdNormal;
    }

    private static string SampleWeighted(Random rng, params (string Label, double Weight)[] options)
    {
        double roll = rng.NextDouble();
        double cumulative = 0.0;
        for (int i = 0; i < options.Length; i++)
        {
            cumulative += options[i].Weight;
            if (roll <= cumulative)
            {
                return options[i].Label;
            }
        }
        return options[^1].Label;
    }
}