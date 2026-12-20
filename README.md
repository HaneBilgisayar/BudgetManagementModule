# BudgetManagementModule

Sentez Live ERP için bütçe yönetim dış modülü. Program numarası `3035`. Hedef çerçeve `net6.0-windows`. Ekranlar WPF’tir.

## Derleme

Gerekenler:

- .NET 6 SDK ve Windows Desktop
- Live ve DevExpress derlemeleri: `E:\SENTEZ\ExtarnalModule\Dlls\x64\`
- İmza dosyası: `E:\SENTEZ\ExtarnalModule\Dlls\Versions\Live.snk`

`.csproj` içindeki `HintPath` değerleri `..\..\Dlls\x64\` ile bu klasöre gider. Çıktıya kopyalanmaz (`Private` false).

```
dotnet build BudgetManagementModule\BudgetManagementModule.csproj -c Release
dotnet test BudgetManagementModule.Tests\BudgetManagementModule.Tests.csproj -c Release
```

Release çıktısı:

```
BudgetManagementModule\bin\Release\net6.0-windows\BudgetManagementModule.dll
```

## Live kopyası

Hedef yol `tools/live-dll-target.txt` dosyasındadır. Bu makinede varsayılan:

```
E:\SENTEZ\Erp\OZGORKEY\2026\BudgetManagementModule.dll
```

Başka bir Live klasörü için o dosyadaki tek satırı değiştirin. Kopyadan sonra kaynak ve hedef SHA256 aynı olmalıdır. Live dosyayı kilitlediyse hedef önce `.bak` adına alınır.

## Başvurulan derlemeler

`DevExpress.Data.v22.1`, `DevExpress.Mvvm.v22.1`, `DevExpress.Xpf.Core.v22.1`, `DevExpress.Xpf.Docking.v22.1`, `DevExpress.Xpf.Grid.v22.1`, `DevExpress.Xpf.Grid.v22.1.Core`, `FastReport`, `LiveCore`, `LiveCore.Desktop`, `Reeb.SqlOM`, `SettingsModule`, `SettingsUIModule`.

NuGet: ClosedXML 0.96.0, Prism.DryIoc 8.1.97, Prism.Wpf 8.1.97.

## Şema

Geçerli damgalar `docs/Sema-Surum-Tablosu.md` içindedir. Şema `1.0.22`, kurulum ve güncelleme Build `22`.

## Git hook

`core.hooksPath` bu depoda kişiye özeldir. Bu makinede Cursor kanca klasörünü gösterir. Ekip üyesi kendi kanca yolunu ayrıca kurar; depo ortak bir hook klasörü taşımaz.

## Yedek zip

Zip alırken `.git/objects`, `bin`, `obj` ve `.vs` klasörlerini dışarıda bırakın. `_tmp_*.ps1` ve `_findstr/` zaten `.gitignore` içindedir.
