// İB 2.1: Yalnızca host iskeleti. Veri dizinleri, yapılandırma, loglama (İB 2.2),
// port seçimi ve yerel ağ kısıtı (İB 2.3) sonraki iş birimlerinde eklenir.
var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.Run();
