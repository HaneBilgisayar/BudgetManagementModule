# ANT-GRUP kabul + Recep notu (16.10.2026)

## Kabul maddeleri

1. **6800 Yemekhane:** Proje 6800’lü onaylı GD01 tip 2 fiş, dört ANT raporunda (GRUP / YÖNETİM / HİZMET 740 / SATIŞ) hiçbir sekmede ve toplamda tutarı artırmaz. Kapak İcmal’deki ANT-HİZMET satırında da artmaz.
2. **ANT-GRUP birleşimi:** Aynı grup + gider çeşidi + hesap için ANT-GRUP ay tutarı = ANT-YÖNETİM + ANT-HİZMET 740 + ANT-SATIŞ ay tutarı.
3. **Kitap sırası:** Bütçe Rapor Kitabı sekmeleri: Kapak İcmal → Kapak → ANT-GRUP → ANT-YÖNETİM → ANT-HİZMET 740 → ANT-SATIŞ → diğerleri. Kitap Kapak İcmal ile açılır.
4. **Menü:** Bütçe Raporları altında ANT-GRUP BÜTÇE menüde görünür; tablo + proje sekmeleri açılır.
5. **Açılış hotfix:** Login sonrası kapak şablon seed doğrulaması çalışmaz; uygulama açılışında yalnızca eksik kolon / tablo uyarısı kalır.

## Recep’e kısa not (kopyala-yapıştır)

Merhaba Recep Bey,

16.10 loglarınıza göre gri ekran / “Yanıt Vermiyor” iki kaynaktan geliyor: login penceresinde DockLayout yarışı ve WorkFlowCardItem SQL timeout. Bunlar LiveCore tarafı.

Bütçe modülünde login sonrası ağır şablon kontrolü açılışı uzatabiliyordu; yeni DLL’de bu kontrol login’den çıkarıldı.

Aynı pakette ANT-GRUP eklendi: üç ANT raporunun ay ay birleşimi. Kitap sırası Kapak İcmal → Kapak → ANT-GRUP → YÖNETİM → HİZMET 740 → SATIŞ. 6800 Yemekhane dört ANT’de ve Kapak İcmal hizmet satırında hesaplanmıyor. Kapak İcmal’deki hizmet satırı ANT-HİZMET toplamını okuyor.

DLL’i kopyalayıp uygulamayı yeniden açmanızı rica ederim. 6800’lü bir GD01 ile dört ANT + Kapak İcmal hizmet satırını kontrol edebilirsiniz.
