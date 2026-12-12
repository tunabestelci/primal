# PRIMAL - Devam Plani (9 Aralik 2026 gecesi)

Bu dosya, yeni bir Claude oturumunun isi kaldigi yerden en kaliteli hale getirmesi icindir.
Yeni oturumda soyle: "D:/unity oyun/primal/DEVAM_PLANI.md dosyasini oku ve oradan devam et."

## Oyunun ozu (kisa)
- Birinci sahis Neandertal av oyunu, How to Fish'ten ilham. Mizrak firlat, iz sur, avi kes, sunakta sat.
- Grafik: yumusak stilize low-poly, sicak altin isik, bloom, pus. Hayvanlar Blender'da prosedurel uretilir
  (`Tools/Blender/*.py`), ada `PrimalIslandBuilder.cs` ile prosedurel kurulur. Sahne: `Assets/_Game/Scenes/Faz0_Ada.unity`.
- 19 tur: Hipparion, Compsognathus, Protoceratops, Smilodon, Entelodon, Glyptodon, Megaloceros, Gastornis,
  Parasaurolophus, Mammoth, Triceratops, Stegosaurus, TRex, WoollyRhino, CaveBear, DireWolf, Ankylosaurus, Velociraptor, Megatherium.
- Kullanicinin en onemli kurallari: ayak izleri ASLA silinmez; her turun kendi izi; grafik kalitesi en onemli sey;
  hayvanlar "AI yapimi" gibi durmamali.
- Blender: `D:/blender.exe -b --factory-startup --python <script>` ile arka planda calistir (makinede 16 GB RAM,
  ayni anda en fazla 3 Blender sureci). Acik GUI Blender'a dokunma.
- Unity MCP: instance `primal@e19d508f48b22195`. Proje git'te degil, dikkatli ol.

## Bu turda yapilanlar (7 paralel ajan)
1. **Izler ve kan** (`PrimalTracks.cs`, `PrimalPrintShapes.cs`, `PrimalCreatureRig.cs`, yeni `PrimalTrailEmitter.cs`, `Editor/PrimalTracksSetup.cs`)
   - Izler 32 m'lik bolgelerde kalici tutuluyor, hic silinmiyor (eski hata: 7000 slotluk halka tampon + 420 sn omur).
   - 19 turun ayri iz sekli; mamut izi yeniden cizildi. Iz, ayak kemiginin taban noktasindan cikiyor, sol ayak aynalaniyor.
   - Dogan her hayvan icin sonu ona cikan hazir iz rotasi (kare basina 4 ms butceyle uretiliyor).
   - Yarali hayvan kan damlatiyor, yara agirlastikca sikliyor; olumde kan gölü.
   - Test: `PrimalTracksSetup.Gallery()`, `Trail("Mammoth")`, `Pretrail("Megaloceros")`, `RenderAtlas()`.
   - Kalan: `PrimalPrey.LeaveTrack` hala bos `PrimalTracks.Add`'i cagiriyor (zararsiz, temizlenebilir).
2. **Ekoloji** (`PrimalEcology.cs`, `PrimalBodyFall.cs`, `PrimalHuntGame/Herd/Prey/PreySpecies`, `Editor/PrimalEcologySetup.cs`, `Editor/PrimalEcologyTests.cs`)
   - 19 tur, ~140 hayvan; her tur kendi biyomunda (mamut + yunlu gergedan sadece Tundra).
   - Surular patikalardan nehre inip su iciyor; yirticilar avlaniyor/dovusuyor; buyuk les yere dusunce `PrimalFeel.HeavyImpact`.
   - Test: `return Primal.EditorTools.PrimalEcologyTests.Run();`
   - Kalan: guneydogu orman/badlands surulerinin nehre rotasi 0.9-1.8 km, cok yol yuruyorlar (yakina su noktasi eklenebilir).
3. **Deri ve kurk** (`primal_creature.py`, `primal_texbake.py`, `run_creatures.py`, creature shader'lari, `PrimalFurLod.cs`, yeni `PrimalFurMotion.cs`, `Editor/PrimalSkinSetup.cs`)
   - Kurk tutamlari deriye gomulu buyuyor, kemiklere agirlikli, yay gecikmesi + ruzgarla sallaniyor.
   - Canli deri: `<Tur>_M.png` maske (islak burun/dudak parlakligi, kulakta arka isik, AO), catlak camur gorunumu kaldirildi.
   - Kalan: son tutam yonu duzeltmesi render edilmedi; Mammoth ~88k ucgen (agir).
4. **Anatomi** (`primal_anatomy.py`, `primal_kit.py`, `primal_bestiary*.py`)
   - 19 turun ayaklari ve bacaklari yeniden (catal toynak, uc parmak, sutun ayak, pati, kus ayagi, tembel hayvan pencesi...).
   - Megaloceros genis kurek boynuz; mamut disi, gergedan boynuzlari, Triceratops boynuzlari, Smilodon disleri, Parasaurolophus ibigi yeni.
   - Entelodon ve Protoceratops govdeleri yeniden.
   - Kalan: `primal_kit.py` icindeki `fur_patch`: Mammoth/WoollyRhino/Megatherium tutamlari yere 3-14 cm giriyor, sosis gibi.
     Mammoth, WoollyRhino, Megatherium, CaveBear, Gastornis 40k ucgen ustu.
   - Iletisim sozlesmesi: `HoofF_L/R`, `HoofB_L/R` kemik ucu tabanda (z=0). Bozma.
5. **Harita** (`PrimalIslandBuilder.cs`, `PrimalLowPolyLit.shader`, `PrimalWater.shader`, yeni `PrimalClimate.cs`, `PrimalSnowflake.shader`)
   - Kuzeyde karli tundra: kar ortusu, donmus zemin, karli kozalaklilar/calilar; oyuncu girince soguk sis + kar yagisi.
   - Tek nehir + A* patikalar + su icme noktalari; 2 yeni tundra patikasi.
   - Kumsal "saydam" gorunumu duzeltildi (sig sahil + kopuk bandi + bulanik renk gecisi): daha dik kiyi, islak kum, ince kopuk.
   - Kalan: son kumsal/kopuk degisikligi ve tundra yakin cekimleri render edilmedi.
   - (world2) Buz kenarlari: `PrimalIce.shader` kiyiya/duvar dibine ruzgar seritli kar, ince kar tozu altindan mavi buz, kiragi kenari
     (vertex a = kiyi, uv0.x = kar birikintisi, uv0.y = 1 kristal sivri). Zemin shader'i kar katmaninin kenarina kar tozu kusagi ekler.
     Gol kiyisindaki dairesel halka kirildi; buzul yan duvarlari dalgali/yumusak, dibinde kar. Agac kari tundra/yukseklige gore 3 kademe.
   - (world2) Buz sivrileri: `BuildIceSpikes` (buzul ustu seraklar, buzul kenari/burnu, kuzey kiyisi, donmus gol kiyisi, paket buz koyu),
     1-15 m, `M_IceSpire`, kapsul carpisma; patika/su noktasi/nehir/capalardan uzak.
   - (world2) Gun/gece: `PrimalDayNight.cs` (ada kokunde "Isik ve Gun Dongusu"), `PrimalEcology.Hour`'u izler; gunes/ay yolu, dogus/batis
     renkleri, mehtapli gece, yildizlar (`PrimalGradientSky` global degerleri), sis/ortam kaymasi; PP hacimleri VP_Night/VP_Golden/VP_Cold/VP_Hot.
     `PrimalClimate` artik bu tabani kullanir. Onizleme: `PrimalWorldShots.Shot(ad, poz, hedef, saat)`. Menu: Primal/Faz 0/Isik ve Post-Process.
6. **Kayalar** (`primal_stonetex.py`, yeni `primal_stonesrc.py`, `primal_rocks_run.py`, `primal_assets.py`, `primal_props3.py`, `PrimalTexturedProps.cs`, `PrimalRockShots.cs`)
   - Catlak agi yok; asinmis yuzey, katmanlar, ustte yosun, liken, su/demir lekeleri; 4096 doku.
   - Simdiye kadar sadece Boulder_1 yeni dokuyla pisirildi. Digerleri icin (birer birer, ~5 dk/is, 3 GB bos RAM ister):
     `bash "D:/unity oyun/primal/Captures/agents/rocks/src/run_final.sh" boulder:2 boulder:3 boulder:4 spire:1 spire:2 basalt:1 basalt:2 rock_arch:1 shrine_altar`
     sonra Unity'de Refresh + `Primal.EditorTools.PrimalTexturedProps.Ensure()`.
7. **Eller ve agirlik hissi** (`primal_hands.py`, `PrimalSpearThrower.cs`, yeni `PrimalHandRig.cs`, `PrimalHandsKit.cs`, `Resources/PrimalHandsKit.asset`, `PrimalFeel.cs`, `PrimalSfx.cs`, `PrimalPlayer.cs`, `PrimalViewmodel.shader`)
   - Kullanicinin el modeli (Hand_LowPoly.obj) 22 kemikli sag/sol el. Parmaklar mizrak sapina kadar kivriliyor.
   - Durumlar: bekleme/yurume salinimi, guc doldurma (titreme), birakma, yeni mizrak alma, tasima.
   - `Footfall` (buyuk hayvan adimi: titreme + gumburtu, surude kisitli) ve `HeavyImpact` (yere yigilma) yazildi, 4 yeni ses.
   - Kalan: eller oyunda HIC gorulmedi (kavrama, avuc yonu, bilek). Menu: Primal > Hands > Render Previews.
     Eski dosyalarin yedegi: `Captures/agents/hands/backup_orig/`.

## Entegrasyon sirasi (tam yeniden kurulum)
1. Hayvanlari uret: `D:/blender.exe -b --factory-startup --python "D:/unity oyun/primal/Tools/Blender/run_creatures.py" -- --parallel 3`
   (~40-50 dk, ilerleme `Captures/blender/creatures.log`)
2. Kayalari pisir (yukaridaki run_final.sh, hayvan uretimi BITTIKTEN sonra, bellek yuzunden).
3. Unity: Refresh, konsolda hata olmadigini kontrol et.
4. `Primal/Faz 0/Adayi Olustur` (uzun surer; konsolda "Dunya haritasi" ve "agac (N karli)" satirlarina bak).
5. `Primal/Faz 0/Av Testini Kur`
6. `PrimalSkinSetup.Apply()`, `PrimalEcologySetup.Apply()`, `PrimalTracksSetup.Apply()`, `PrimalTexturedProps.Ensure()`, gerekirse `PrimalHandsSetup.Apply()`.
7. Sahneyi kaydet.

## Bu gecenin sonundaki durum
- 19 hayvan yeni anatomi + deri/kurk ile Blender'da uretildi ve Assets'e yazildi (hatasiz, 24 dk). ADIM 1 TAMAM.
- Tum kayalar + sunak yeni tas dokusuyla pisirildi. ADIM 2 TAMAM.
- Proje hatasiz derleniyor.
- YAPILMADI: ada yeniden kurulumu (ADIM 4) calismadi; Unity o sirada Play modundaydi. ADIM 3-7 kaldi.
  Sahnedeki PrimalWorldMap su an bos ("harita=False"): hayvanlar biyom/nehir rotasi olmadan calisir, ada kurulunca duzelir.

## Siradaki tur icin oncelik listesi (kalite)
1. Play modunda test: eller (kavrama/yon), izler ayaga oturuyor mu, hazir rotalar, kan izi, ~140 hayvanla FPS.
2. `fur_patch` duzeltmesi (anatomi + deri birlikte), agir turlerde ucgen azaltma.
3. Her turun oyun ici yakin cekimi (`Primal/Faz 0/Hayvan Fotograflari`), cirkin duranlari tek tek duzelt.
4. Kalan kayalarin pisirilmesi ve oyun ici kontrolu; kumsal ve tundra yakin cekimleri.
5. Guneydogu surulerine yakin su noktasi.
6. Kullanici her turdan sonra ekran goruntusu ister; oyun ici goruntuleri gonder.

## 10 Aralik turu (6 ajan + lider) - TAMAMLANDI
- Harita: MapScale 2.45 (yaricap ~735 m), tundra %25 / col %20 / yesil %50, buzul (vadide, kalin, karli ust), 17 donmus gol,
  col (kumul, mesa, vaha, camur birikintisi), mantar biyomu kaldirildi (enum Glade duruyor, uretilmiyor), dogal hayvan patikalari,
  32 su noktasi, kayalar biyoma gore (_Desert/_Tundra malzeme varyantlari), kaya cakismasi yok. Ada kurulu + sahne kayitli.
- Iz: ayak kemiginin bastigi anda (orta durus) tek iz; hazir rotalar ayni adim duzeni. Kalan: kosuda ayak izin etrafinda 0.3-0.7 m kayiyor (foot IK yok).
- El: yururken ustten kavrama, sol tik = havaya atip alttan cirit tutusu -> ger -> firlat; PrimalHandRig.PlayCut kesim hareketi. Kalan: tam gerilmede sag el hafif pence.
- Doku bosluklari: UV kenar dolgusu, AO kup, kaya _LockData, reimport duzeltildi. Kurk: shell'ler yanlis alt mesh'e ciziliyordu (govde artik son alt mesh), tam kurk kaplama.
- Davranis: dodge agirliga gore (800kg+ sadece bas cekme), "kacindi" yazisi yok, Compsognathus zayiflatildi, yirticilar su basinda pusu.
- Kesim: bakilan bolge (bacak/bas/kuyruk/govde dilimi <=400kg) F basili -> darbe+kan -> parca kopar. Ilk kesimde les statik mesh'e cevrilir.
  Olum fizigi: mamut ucma hatasi duzeldi (Push kuvveti parca kutlesine gore, ragdoll hiz siniri).
- Kalanlar: kopan parcalar biraz kaba gorunuyor; DireWolf arka bacak arasi benekler; Gastornis bakilmadi;
  Ankylosaurus/Megaloceros/Hipparion ~44k ucgen; hicbir sey gercek fare/klavye ile elle oynanmadi.

## 11 Aralik turu - TAMAMLANDI
- Kesim: PrimalMeatCut.shader (mermer et, yag halkasi, kemik kesiti), uzuvlar kemik ortasindan duzlemle kesilir, PrimalMeatPiece (parca oyuncunun onune duser, etiket+cerceve+kan+toz), dilimler <=400kg. Test: Editor/PrimalButcherShots.cs RunSpecies.
- Mamut: kurk "hang" modu (PrimalCreatureCommon.hlsl), 3.3 m kivrik disler. Hang ayrica Megatherium/WoollyRhino/CaveBear'da acik. Smilodon kafasi buyuk kedi olarak yeniden (primal_bestiary2.py).
- Rutin: PrimalPreyRoutine (aclik/susuzluk/yorgunluk, uyku+nobetci, suya toplu gitme), PrimalPackHunt (suru avi). Debug: Primal/Debug menuleri, Census().
- Dışkı: PrimalDung* (turlere gore, yaslanir, 48 saat). Yetenekler: PrimalSkills + SkillDefinition (PlayerPrefs, TryBuy/Unlock), hepsi baslangicta kilitli; menu Primal/Yetenekler. Iz ve dışkı ayni oyun saati.
- Anim: ayak kilidi (iki kemik IK, yakin LOD), su kiyisi duzeltmesi, mamut ragdoll gerilmesi (StiffenJoints), FP el tutusu.
- Dunya: buz kenari gecisleri, 82 sivri buz kumesi, PrimalDayNight (gunes/ay/yildiz), biyom post-process profilleri. Ada yeniden kuruldu + kayitli.
- Modeller: _sway_uv delik hatasi duzeldi, Gastornis yeniden, 14 tur ~23k ucgene indi (TRI_BUDGET).
- Kalanlar: su icerken agiz suya ~0.5 m kisa; Stegosaurus/Triceratops kesik birlesiminde ince cizgi; buzul cevresinde kucuk buz sivrileri fazla olabilir; yakalama aninda isaret parmagi; hicbiri elle oynanmadi.

## 12 Aralık turu (13 madde) - TAMAMLANDI
Ajan notları ve render'lar: Captures/agents/{cam,ai,player,carcass,bugs}/, ortak kurallar Captures/agents/round12/RULES.md (PLAY.lock protokolü).
- **İzleme kamerası:** `PrimalSpectatorCam.cs`.
  - F1 aç/kapat. `,` `.` hayvan, PgUp/PgDn tür, N aksiyon, M kamera modu. 1-5 tuşları 1x-16x hız, P duraklat.
  - `PrimalFeel.DebugTimeScale` hook'u.
- **AI:**
  - Yırtıcılar 18:45-07:15 avlanır. Çaresizken gündüz avlanır ve insana saldırır.
  - Rüzgârla koku alma.
  - Kin: vurulan hayvan ve sürüsü 150 sn saldırır.
  - Dövüş odağı histerezisli.
  - Yavrular zayıf ve tecrübesiz.
  - Leş yeme (`TryHunt` önce leşe bakar).
  - Mağaraya sadece ayı girer. Yuva ve hedefler karaya kısıtlı (`PrimalEcology.OnLand`/`ToLand`).
  - Denge tablosu `Captures/agents/ai/balance.md`. T-Rex ~13 gövde isabeti. `PrimalHuntSetup.ApplyBalance()`.
  - Yeni dosyalar: `PrimalPreyMind.cs`, `Editor/PrimalAiTests.cs`.
- **Oyuncu:**
  - Sağ tık basılı: at-yakala-ger, bırakınca fırlat. Sol tık: yakın dövüş saplaması (%40 hasar).
  - F: bıçak (`Knife.fbx`, `Tools/Blender/primal_knife.py`). Kesim bıçakla, sol tık basılı.
  - Yeni dosyalar: `PrimalSpearThrower.Knife.cs`, `PrimalSpearThrower.Melee.cs`.
- **Leş:**
  - Kesim sırası: bacaklar ve kafa önce, sonra gövde.
  - Bir kesim tek parça verir.
  - `AnatomicalShares` bacak %8-12.
  - Çürüme (`PrimalDecay.cs`): 48 saatte çürük → iskelet, 60 saatte kaybolur.
  - Isırık çukurları (`PrimalCarcass.Bite` API).
  - Yara → kabuk → kalıcı iz (`PrimalWounds.cs`, 30 oyun saati).
  - Satış değeri yenen kütleye ve çürümeye göre düşer.
- **Buglar:**
  - Takılma tespiti ve engel ızgarası (`PrimalObstacleSteer.cs`): kaya penetrasyonu 13→1, buz 14→2.
  - Ölümde kafa eklemsiz kalma düzeltildi (`EnsureJoints`).
  - Mamut dişleri yere batmıyor.
  - Buz sivrileri tıknaz serak (menü "Buz Sivrilerini Yenile").
  - Tundra kayalarına kar örtüsü.
  - Uzun bacaklılar sığ suya girip içer (oyunda doğrulanmadı).
  - Ayı kafası yere girmiyor.
- **Kalanlar:**
  - Ölü mamutun hortumu render'da görünmüyor (eklemler sağlam, sebep belirsiz).
  - Megaloceros, Parasaurolophus ve Gastornis'in ağzı suya yine kısa kalabilir.
  - T-Rex ayak kayması 0.16 m.
  - Yakın dövüş saplaması yukarıdan (overhand) vuruluyor.
  - El pozları kodda varsayılan, Inspector'a kaydedilmedi.
  - Hiçbiri gerçek klavye/fare ile oynanmadı.
