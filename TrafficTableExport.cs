using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

partial class Win
{
    void ExportPacketTable()
    {
        SaveTrafficTable("packets",
            new[] { "id", "time_utc", "protocol", "source_ip", "source_port", "destination_ip", "destination_port", "size_bytes" },
            packetTable.Items.OfType<PacketSample>().Select(packet => new object[] {
                packet.Id, packet.Time.ToString("O", CultureInfo.InvariantCulture), packet.Protocol,
                packet.Source, packet.SourcePort, packet.Destination, packet.DestinationPort, packet.Length
            }));
    }

    void ExportConnectionTable()
    {
        string snapshot = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        SaveTrafficTable("connections",
            new[] { "snapshot_utc", "process", "pid", "protocol", "local_ip", "local_port", "remote_ip", "remote_port",
                "state", "upload_bytes_per_second", "download_bytes_per_second", "ip_bytes", "packets" },
            connectionTable.Items.OfType<ConnectionDisplay>().Select(row => {
                var flow = row.Flow;
                return new object[] {
                    snapshot, flow.Process,
                    flow.Pid > 0 ? flow.Pid : null, flow.Protocol, flow.Key.LocalAddress, flow.Key.LocalPort,
                    flow.Key.RemotePort > 0 ? flow.Key.RemoteAddress : null,
                    flow.Key.RemotePort > 0 ? flow.Key.RemotePort : null, flow.State,
                    flow.RatesAvailable ? flow.UploadBps : null, flow.RatesAvailable ? flow.DownloadBps : null,
                    flow.Measured ? flow.UploadBytes + flow.DownloadBytes : null, flow.Measured ? flow.Packets : null
                };
            }));
    }

    void SaveTrafficTable(string name, string[] columns, IEnumerable<object[]> source)
    {
        var rows = source.ToArray();
        if (rows.Length == 0) {
            Say(UI("В таблице нет строк для экспорта.", "There are no rows to export."), true);
            return;
        }
        var save = new SaveFileDialog {
            Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv",
            FileName = $"{name}-{DateTime.UtcNow:yyyyMMdd-HHmmss}Z.csv"
        };
        if (save.ShowDialog(this) != true) return;
        try {
            using var output = new StreamWriter(save.FileName, false, new UTF8Encoding(true));
            output.WriteLine(string.Join(",", columns));
            foreach (var row in rows) output.WriteLine(string.Join(",", row.Select(CsvCell)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            Say(error.Message, true);
            return;
        }
        Say(UI("Таблица экспортирована.", "Table exported."), false);
    }

    static string CsvCell(object value)
    {
        if (value == null) return "";
        var text = Convert.ToString(value, CultureInfo.InvariantCulture);
        // Some spreadsheet apps interpret even quoted CSV strings as formulas.
        if (value is string && text.TrimStart() is { Length: > 0 } trimmed && trimmed[0] is '=' or '+' or '-' or '@')
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
