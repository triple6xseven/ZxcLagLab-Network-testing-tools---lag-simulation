using System;
using System.Diagnostics;
using System.IO;

partial class Win {
    void CardAbout(){
        var c=Card(UI("О программе и лицензии","About and licenses"));
        c.Children.Add(Tx("zxc LagLab "+Engine.Version+" · .NET "+Environment.Version+" · WinDivert 2.2.2",13,true));
        c.Children.Add(Tx(UI("WinDivert — отдельный компонент basil, LGPLv3. Его лицензия и соответствующие исходники входят в комплект. Собственная лицензия zxc LagLab не ограничивает права на сторонние компоненты.","WinDivert is a separate component by basil, licensed under LGPLv3. Its license and corresponding source are included. The zxc LagLab license does not limit third-party rights."),12,false,"Sub"));
        void Open(string relative){try{Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,relative)){UseShellExecute=true});}catch(Exception e){Say(e.Message,true);}}
        Actions(c,(UI("Лицензия программы","Application license"),()=>Open("LICENSE")),(UI("Сторонние компоненты","Third-party notices"),()=>Open("THIRD-PARTY-NOTICES.txt")),("WinDivert LGPL",()=>Open("licenses/WinDivert-LICENSE.txt")),(UI("Исходники WinDivert","WinDivert source"),()=>Open("licenses/WinDivert-2.2.2-source.zip")));
        const string bitcoin = "bc1qccr4u54zen9hqla573kxayy5mm58l96gnnkdey";
        const string ethereum = "0xF60d8A7e8bfa8402FE9A6f408682E929e18E5B10";
        c.Children.Add(Tx(UI("Поддержать разработку", "Support development"), 14, true));
        c.Children.Add(Tx(UI("Донаты добровольные. Бета остаётся бесплатной.", "Donations are optional. The beta remains free."), 12, false, "Sub"));
        c.Children.Add(Tx("Bitcoin (BTC) · " + bitcoin, 12));
        c.Children.Add(Tx("Ethereum (ETH, Ethereum mainnet) · " + ethereum, 12));
        Actions(c, (UI("Копировать адрес BTC", "Copy BTC address"), () => CopyWallet(bitcoin)),
            (UI("Копировать адрес ETH", "Copy ETH address"), () => CopyWallet(ethereum)));

        void CopyWallet(string address)
        {
            try { System.Windows.Clipboard.SetText(address); Say(UI("Адрес скопирован.", "Address copied."), false); }
            catch (System.Runtime.InteropServices.ExternalException error) { Say(error.Message, true); }
        }
    }
}
