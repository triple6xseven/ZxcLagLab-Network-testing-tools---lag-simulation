using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

partial class Win
{
    string tcpCopyExportOverride;
    void EditTcpPacketCopy(PacketSample sample)
    {
        var header = sample.Header;
        if (!PacketCodec.CanEditTcp(header, sample.Data.Length)) return;
        var content = new StackPanel { Margin = new Thickness(18) };
        var dialog = CreatePacketEditorWindow(UI("Редактор TCP-копии", "TCP copy editor"), content, 720, 710);
        content.Children.Add(Tx(UI("Офлайн-черновик. Измените поля и экспортируйте копию IP-пакета.",
            "Offline draft. Edit the fields and export a copy of the IP packet."), 13));

        var fields = new UniformGrid { Columns = 2 };
        content.Children.Add(fields);
        TextBox Field(string label, uint value, string format = "D")
        {
            var cell = new StackPanel { Margin = new Thickness(0, 4, 10, 4) };
            var input = new TextBox { Text = value.ToString(format, CultureInfo.InvariantCulture), MaxLength = 10, Tag = label };
            cell.Children.Add(Tx(label, 12));
            cell.Children.Add(input);
            fields.Children.Add(cell);
            return input;
        }

        TextBox source = Field(UI("Порт источника", "Source port"), (uint)header.SourcePort);
        TextBox destination = Field(UI("Порт назначения", "Destination port"), (uint)header.DestinationPort);
        TextBox sequence = Field("SEQ", header.Sequence);
        TextBox ack = Field("ACK", header.Ack);
        TextBox flags = Field(UI("Флаги TCP (hex, 1 байт)", "TCP flags (hex, 1 byte)"), header.Flags, "X2");
        TextBox window = Field(UI("Окно TCP", "TCP window"), BinaryPrimitives.ReadUInt16BigEndian(sample.Data.AsSpan(header.TransportOffset + 14)));
        TextBox ttl = Field("TTL / Hop Limit", header.HopLimit);
        int dataLength = header.Length - header.PayloadOffset;
        content.Children.Add(Tx(UI("Данные приложения (hex)", "Application data (hex)") + $" · {dataLength} B", 12));
        var hex = new TextBox {
            Text = Convert.ToHexString(sample.Data.AsSpan(header.PayloadOffset)),
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 78,
            MaxLength = 140000, IsReadOnly = dataLength == 0, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        content.Children.Add(hex);
        var status = Tx("", 12, false, "Sub");
        content.Children.Add(status);
        var preview = new TextBox {
            Text = PacketCodec.HexAscii(sample.Data), IsReadOnly = true, AcceptsReturn = true,
            Height = 140, FontFamily = new FontFamily("Consolas"),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        uint Read(TextBox input, uint max, string label, NumberStyles style = NumberStyles.Integer)
        {
            if (uint.TryParse(input.Text.Trim(), style, CultureInfo.InvariantCulture, out uint value) && value <= max)
                return value;
            throw new FormatException(UI("Проверьте поле: ", "Check field: ") + label);
        }
        byte[] MakeDraft()
        {
            var data = Convert.FromHexString(string.Concat(hex.Text.Where(c => !char.IsWhiteSpace(c))));
            if (data.Length != dataLength)
                throw new FormatException(UI("Сохраните исходную длину данных.", "Keep the original data length."));
            var bytes = PacketCodec.EditTcpCopy(sample.Data,
                (ushort)Read(source, ushort.MaxValue, UI("Порт источника", "Source port")),
                (ushort)Read(destination, ushort.MaxValue, UI("Порт назначения", "Destination port")),
                (byte)Read(ttl, byte.MaxValue, "TTL / Hop Limit"),
                Read(sequence, uint.MaxValue, "SEQ"), Read(ack, uint.MaxValue, "ACK"),
                (byte)Read(flags, byte.MaxValue, UI("Флаги", "Flags"), NumberStyles.HexNumber),
                (ushort)Read(window, ushort.MaxValue, UI("Окно TCP", "TCP window")), data);
            preview.Text = PacketCodec.HexAscii(bytes);
            status.Text = UI("Контрольные суммы пересчитаны.", "Checksums recalculated.");
            return bytes;
        }
        void TryDraft(Action<byte[]> action)
        {
            try { action(MakeDraft()); }
            catch (Exception error) when (error is FormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                status.Text = error.Message;
                preview.Text = "";
            }
        }
        var buttons = Actions(content,
            (UI("Обновить предпросмотр", "Refresh preview"), () => TryDraft(_ => { })),
            (UI("Экспорт TCP-копии…", "Export TCP copy…"), () => TryDraft(bytes => {
                var save = new SaveFileDialog {
                    Filter = UI("Двоичный IP-пакет", "Raw IP packet") + "|*.bin",
                    FileName = "tcp-copy-" + sample.Id + ".bin"
                };
                string output = tcpCopyExportOverride;
                if (output == null)
                {
                    if (save.ShowDialog(dialog) != true) return;
                    output = save.FileName;
                }
                File.WriteAllBytes(output, bytes);
                status.Text = UI("TCP-копия сохранена.", "TCP copy saved.");
            })));
        ((Button)buttons.Children[1]).Tag = "export-tcp-copy";
        content.Children.Add(preview);
        dialog.ShowDialog();
    }
}
