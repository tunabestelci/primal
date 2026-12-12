// Primal / Creature ortak: malzeme verisi + kil hareketi (govde, kil kilitleri ve kurk kabuklari ayni veriyi kullanir)
#ifndef PRIMAL_CREATURE_COMMON
#define PRIMAL_CREATURE_COMMON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
TEXTURE2D(_BumpMap);  SAMPLER(sampler_BumpMap);
TEXTURE2D(_FurNoise); SAMPLER(sampler_FurNoise);
TEXTURE2D(_DetailNormal); SAMPLER(sampler_DetailNormal);
TEXTURE2D(_MaskMap);  SAMPLER(sampler_MaskMap);

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor;
    half _UseTex;
    half _BumpScale;
    half _Saturation;
    half _Wrap;
    half4 _ShadowTint;
    half4 _ScatterColor;
    half _Scatter;
    half _AmbientStrength;
    half4 _GroundBounce;
    half _OcclusionStrength;
    half4 _RimColor;
    half _RimPower;
    half _RimStrength;
    half _BackRim;
    half _SpecStrength;
    half _SkyReflect;
    half _SkinSpec;
    // kurk kabuklari
    half _FurLength;
    half _FurDensity;
    half _FurDroop;
    half _FurRootDark;
    half _FurThin;
    half _ShellH;
    half _FurComb;
    half _FurTipLight;
    half _FurHang;      // uzun yun sarkmasi (mamut), 0 = kapali
    half _FurLoft;
    half _FurHangLift;
    // ince detay (yakin plan) + kovuk koyulugu
    float _DetailTiling;
    half _DetailStrength;
    half _Cavity;
    // canli deri: _MaskMap R = islaklik (burun, dudak, goz cevresi), G = incelik (isik gecirgenligi), B = AO
    half _UseMask;
    half _WetGloss;
    half4 _SSSColor;
    half _SSS;
    half _AOStrength;
    // kil kilitleri: boyuna kil cizgisi
    half _StrandTiling;
    half _StrandStrength;
    half _LockSplitStart;
    // hareket: ruzgar + govde ataleti
    half _SwayStrength;
    half _LockData;
    half _WindStrength;
    half _WindSpeed;
CBUFFER_END

// Hayvan basina hareket verisi (PrimalFurMotion her kare MaterialPropertyBlock ile yazar; yoksa 0 = durgun).
// _FurMotionA / _FurMotionB: kalca ve bas cevresindeki kil ataleti (dunya uzayi, boy basina yer degistirme)
// _FurHipsWS / _FurHeadWS: iki ucun dunya konumu (aradaki noktalar karisim alir)
float4 _FurMotionA;
float4 _FurMotionB;
float4 _FurHipsWS;
float4 _FurHeadWS;

half3 PrimalAlbedo(half3 c)
{
    half lum = dot(c, half3(0.299, 0.587, 0.114));
    return max(0, lerp(lum.xxx, c, _Saturation)) * _BaseColor.rgb;
}

// Ruzgar: bitki shader'iyla ayni yon (1, 0, 0.6); yavas esinti zarfi + tutam basina faz farki
float3 PrimalWind(float3 posWS, float phase)
{
    float t = _Time.y * _WindSpeed;
    float3 dir = float3(0.857, 0.0, 0.514);
    float3 side = float3(-dir.z, 0.0, dir.x);
    float gust = 0.5 + 0.5 * sin(t * 0.37 + dot(posWS.xz, float2(0.045, 0.03)));
    float s1 = sin(t * 2.1 + phase * 1.7 + dot(posWS.xz, float2(0.6, 0.4)));
    float s2 = sin(t * 3.3 + phase * 2.9 + posWS.y * 1.3);
    return (dir * (0.45 + 0.55 * s1) * (0.35 + 0.65 * gust) + side * s2 * 0.3) * _WindStrength;
}

// Bu noktadaki govde ataleti: kalca -> bas ekseni boyunca iki olcumun karisimi
float3 PrimalBodyMotion(float3 posWS)
{
    float3 ax = _FurHeadWS.xyz - _FurHipsWS.xyz;
    float w = saturate(dot(posWS - _FurHipsWS.xyz, ax) / max(dot(ax, ax), 1e-4));
    return lerp(_FurMotionA.xyz, _FurMotionB.xyz, w);
}

// Kil kilidi salinimi: uv1.x = faz + t (kokten uca 0..1), uv1.y = kilit boyu (m). Govde ve sert parcalar (0, 0) -> hareketsiz.
// Uc kokten t^2 ile daha cok savrulur; savrulma boyun yarisiyla sinirli, yana savrulan uc hafif kalkar (kil uzamis gorunmez).
float3 PrimalTuftSway(float3 posWS, float2 uv1)
{
    float L = uv1.y * _LockData;
    if (L <= 0.0001) return posWS;
    float phase = floor(uv1.x);
    float t = saturate(uv1.x - phase);
    float k = t * t * L * _SwayStrength;
    // uzun kilitte faz t ile kayar: kilit tek parca cubuk gibi degil, dalga gibi kivrilir
    float3 off = (PrimalBodyMotion(posWS) + PrimalWind(posWS, phase + t * 0.8)) * k;
    float m = length(off);
    float lim = 0.5 * L;
    off *= m > lim ? lim / max(m, 1e-4) : 1.0;
    m = min(m, lim);
    off.y += 0.35 * m * m / max(L, 0.01);
    return posWS + off;
}

// Kilit ucu catallanmasi: uv2.y catal sayisi (0 = yok). Genis yuz boyunca konum x = cos(cevre) (on/arka yuzde ayni)
// catal merkezlerine uzaklikla, uca dogru acilan bosluklar kesilir -> tek parca yaprak ucu yerine ayrisan kil demeti.
// Renk, derinlik ve golge gecislerinin hepsi ayni kesimi yapar.
void PrimalLockClip(float2 uv1, float2 uv2)
{
    // _LockData = 0: kilit verisi (uv1/uv2) olmayan mesh (kaya, sunak). Bu kanallar meshte yoksa GPU'ya cop deger
    // gelebiliyor -> salinim ada kenarlarinda dikis acip, catal kesimi yuzeyde delik aciyordu (gokyuzu goren catlaklar).
    if (_LockData > 0.5 && uv1.y > 0.0001 && uv2.y > 0.5)
    {
        float t = saturate(uv1.x - floor(uv1.x));
        float x = cos(uv2.x * 6.2831853) * 0.5 + 0.5;
        float f = frac(x * uv2.y);
        float b = min(f, 1.0 - f) * 2.0;                 // catal kenarinda 0, ortasinda 1
        float open = smoothstep(_LockSplitStart, 1.0, t);
        clip(b - open * 0.9);
    }
}

// Tum gecislerde (renk, golge, derinlik) ayni konum: aksi halde derinlik onceligi kilitleri keser
float3 PrimalCreaturePosWS(float3 positionOS, float2 uv1)
{
    return PrimalTuftSway(TransformObjectToWorld(positionOS), uv1);
}

// ============================================================================================================
// Yara / yara izi / les isirigi / curume (PrimalWounds MaterialPropertyBlock ile yazar; yoksa hepsi 0 = etkisiz)
// Konumlar mesh'in BIND (dinlenme) uzayinda: uv3 (TEXCOORD3) = dinlenme kose konumu (PrimalRestUV ekler).
// Iskelet ne kadar oynarsa oynasin yara derinin ayni yerinde kalir; kasaplikta statik mesh ve parcalara uv3 tasinir.
//   _WoundPos[i]  xyz merkez (dinlenme), w yaricap (dinlenme birimi)
//   _WoundDir[i]  xyz desenin yan ekseni (dinlenme, birim), w siddet 0..1 (eksi: deri acilmadi, yalniz ezik); isirikta uzama
//   _WoundData[i] x iyilesme 0 taze kan .. 0.45 kabuk .. 1 yara izi, y tur (0 saldiri deseni, 1 les isirigi, 2 goz, 3 kirik morlugu), z derinlik (m), w tohum
//   _SkinState    x yara sayisi, y metre / dinlenme birimi
//   _Decay        x curume 0..1, y siskinlik 0..1, z cokme 0..1, w hayvan boyu (m; 0 = curume yok)
// ============================================================================================================
#define PRIMAL_MAX_WOUNDS 16
float4 _WoundPos[PRIMAL_MAX_WOUNDS];
float4 _WoundDir[PRIMAL_MAX_WOUNDS];
float4 _WoundData[PRIMAL_MAX_WOUNDS];
float4 _WoundNrm[PRIMAL_MAX_WOUNDS];     // xyz deri normali (dinlenme), w desen dilimi (PrimalWoundMarks.Mark)
float4 _WoundFlow[PRIMAL_MAX_WOUNDS];    // xyz yaranin acildigi andaki yercekimi (dinlenme), w acilis ani (sn)
float4 _WoundRunA[PRIMAL_MAX_WOUNDS];    // akinti cikislari: yan0, asagi0, yan1, asagi1 (dinlenme birimi; asagi > 1e5 = yok)
float4 _WoundRunB[PRIMAL_MAX_WOUNDS];    // yan2, asagi2, iz yaricapi, ana akinti boyu
float _PrimalNow;
TEXTURE2D_ARRAY(_WoundMarks); SAMPLER(sampler_WoundMarks);      // R kesik uzakligi, G derinlik, B ezik, A siyrik
#define MARK_RANGE 0.16                  // PrimalWoundMarks.Range
float4 _SkinState;
float4 _Decay;

float PrimalHash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// yumusak deger gurultusu (3B)
float PrimalVNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    float a = PrimalHash13(i), b = PrimalHash13(i + float3(1, 0, 0)), c = PrimalHash13(i + float3(0, 1, 0)), d = PrimalHash13(i + float3(1, 1, 0));
    float e = PrimalHash13(i + float3(0, 0, 1)), g = PrimalHash13(i + float3(1, 0, 1)), h = PrimalHash13(i + float3(0, 1, 1)), k = PrimalHash13(i + float3(1, 1, 1));
    return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
}

float4 _WoundDown, _WoundFwd;     // dinlenme uzayinda yercekimi asagisi / govde ileri (PrimalWounds.RestAxes)
float PrimalBiteD(float3 D, float4 wdir, float r, float seed);
float PrimalTeeth(float3 D, float4 wdir, float r, float seed);

// Saldiri deseni: yaranin teget duzlemindeki doku. x: kesik uzakligi (-1..1, MARK_RANGE * r biriminde), y derinlik, z ezik, w siyrik
float4 PrimalMark(float3 D, float3 U, float4 N, float r, float lod)
{
    float2 q = float2(dot(D, U), dot(D, cross(N.xyz, U))) / r;
    float pn = dot(D, N.xyz) / r;
    if (max(abs(q.x), abs(q.y)) >= 1.0 || pn < -1.0 || pn > 0.8) return float4(-1, 0, 0, 0);
    float4 k = SAMPLE_TEXTURE2D_ARRAY_LOD(_WoundMarks, sampler_WoundMarks, q * 0.5 + 0.5, N.w, lod);
    float f = smoothstep(-1.0, -0.65, pn);          // uzvun arka yuzune tasmasin
    return float4(lerp(-1.0, k.x * 2.0 - 1.0, f), k.y, k.z * f, k.w * f);
}
// Siddet: hafif vurusta yalniz en derin elemanlar deriyi acar
float PrimalMarkOpen(float depth, float sev) { return smoothstep(-0.08, 0.06, depth - (1.0 - max(sev, 0.0) * 1.15)) * step(0.001, sev); }

// Deri ustunde akan kan. Sabitler ve yol PrimalWounds.Marks.cs (RunHash, RunDelay, RunTau, RunLen, RunMeander) ile AYNI.
float PrimalRunX(float t, float delay, float tau, float ph)
{
    float x = max(0.0, t - delay) / tau;
    x += 0.12 * (sin(x * 7.0 + ph) - sin(ph));
    return 1.0 - exp(-1.15 * max(0.0, x));
}
float PrimalMeander(float s, float w, float h) { return w * 1.5 * sin(s / (w * 9.0) + h * 6.28) * saturate(s / (w * 8.0)); }

// x: kaplama 0..1, y: kalinlik (w birimi). Gorunus blood ajaninin dosyasinda (round 15).
#include "PrimalBloodRuns.hlsl"

// Kose itmesi (dunya): isirik krateri iceri coker, taze kesik hafif acilir, curumede siskinlik / cokme.
// rp.w: itme agirligi (govde 1, uzuv/bas az, kulak/toynak ~0, kil kilidi ve goz/dis/boynuz 0; PrimalRestUV)
float3 PrimalSkinDisplace(float3 posWS, float3 nWS, float4 rp4)
{
    float3 rp = rp4.xyz;
    float wk = rp4.w;
    float hk = saturate(wk * 20.0);      // yara itmesi: ince kabuk/kart degilse tam
    int cnt = (int)_SkinState.x;
    float inf = _SkinState.z;
    float3 off = 0;
    [loop] for (int i = 0; i < PRIMAL_MAX_WOUNDS; i++)
    {
        if (i >= cnt) break;
        float4 wp = _WoundPos[i], wd = _WoundData[i];
        float r = max(wp.w, 1e-5);
        float3 D = rp - wp.xyz;
        if (dot(D, D) > r * r * 9.0) continue;
        if (wd.y > 2.5)
        {
            // kirik bacak: sislik
            float f = saturate(1.0 - length(D) / r); f = f * f * (3.0 - 2.0 * f);
            off += nWS * wd.z * f * hk;
        }
        else if (wd.y > 1.5)
        {
            // bos goz cukuru: goz kuresi (agirligi 0 olan sert ada) hic cizilmez, deri dik kenarla iceri coker
            float d = length(D) / r;
            if (wk <= 0.0001 && d < 0.56) return float3(asfloat(0x7fc00000), asfloat(0x7fc00000), asfloat(0x7fc00000));
            off -= nWS * wd.z * (1.0 - smoothstep(0.3, 0.74, d)) * hk;
        }
        else if (wd.y > 0.5)
        {
            // cene isirigi: elips krater (dis sirasi yayi), kenar hafif kabarik, dis delikleri
            float d = PrimalBiteD(D, _WoundDir[i], r, wd.w);
            float f = saturate(1.0 - d * d); f *= f;
            f *= 0.55 + 0.9 * PrimalVNoise(D / (r * 0.4) + wd.w * 9.0);       // duzensiz derinlik
            float lip = saturate(1.0 - abs(d - 1.05) / 0.2) * 0.12;
            float tooth = PrimalTeeth(D, _WoundDir[i], r, wd.w);
            off += nWS * wd.z * (lip - f - tooth * 0.18) * hk;
        }
        else
        {
            // saldiri deseni: derin yerler coker, ezik siser, enfeksiyonda cevre siser
            float4 mk = PrimalMark(D, _WoundDir[i].xyz, _WoundNrm[i], r, 3.0);
            float open = PrimalMarkOpen(mk.y, _WoundDir[i].w) * smoothstep(-0.25, 0.4, mk.x);
            off -= nWS * wd.z * open * mk.y * saturate(1.0 - wd.x * 2.0) * hk;
            off += nWS * wd.z * 0.5 * mk.z * saturate(1.0 - wd.x * 1.6) * abs(_WoundDir[i].w) * hk;
            float sw = saturate(1.0 - length(D) / (r * 1.3));
            off += nWS * wd.z * 1.3 * inf * sw * sw * saturate(1.0 - wd.x * 1.2) * hk;
        }
    }
    // curume: once siskinlik (gaz), sonra cokme (et erir, deri kemiklere oturur)
    if (_Decay.w > 0.0)
    {
        float sz = _Decay.w;
        float n = PrimalVNoise(rp * max(_SkinState.y, 1e-5) * (3.0 / sz));
        off += nWS * sz * wk * (_Decay.y * 0.035 * (0.6 + 0.8 * n) - _Decay.z * 0.045 * (0.5 + n));
    }
    return posWS + off;
}

// Asagi akan kan cizgileri (dinlenme -Y = yercekimi). D: yaraya gore konum, r: yara yaricapi, L: cizgi boyu.
half PrimalStreak(float3 D, float3 wpos, float r, float seed, float L)
{
    float3 dn = dot(_WoundDown.xyz, _WoundDown.xyz) > 0.5 ? _WoundDown.xyz : float3(0, -1, 0);
    float3 fw = dot(_WoundFwd.xyz, _WoundFwd.xyz) > 0.5 ? _WoundFwd.xyz : float3(0, 0, 1);
    float3 sd = cross(dn, fw);
    float dy = dot(D, dn);
    if (dy <= -r * 0.3 || dy > L) return 0;
    bool flank = abs(dot(wpos, sd)) > r * 1.5;
    float ac = flank ? dot(D, fw) : dot(D, sd);   // yan yuzde govde boyunca, gogus/kicta yana yayilir
    // derinlik siniri: cizgi govdenin icinden gecip karsi yana / uzak bacaga cikmasin (asagi indikce egrilik payi)
    float pc = abs(flank ? dot(D, sd) : dot(D, fw));
    float lim = r * 1.4 + max(dy, 0.0) * 0.6;
    if (pc > lim) return 0;
    half nearK = (half)smoothstep(lim, lim * 0.75, pc);
    half m = 0;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float hk = frac(sin(seed * 12.9898 + k * 78.233) * 43758.5453);
        float lk = L * (0.4 + 0.6 * frac(hk * 7.13));
        float t = saturate(dy / lk);
        float c = (hk - 0.5) * r * 1.3 + sin(dy / (r * 0.8) + hk * 6.28) * r * 0.12 * t;
        float w = r * (0.09 + 0.06 * hk) * (1.0 - 0.6 * t) + r * 0.025;
        half body = (half)(smoothstep(w, w * 0.4, abs(ac - c)) * step(-r * 0.3, dy) * step(dy, lk));
        float de = length(float2(ac - c, (dy - lk) * 0.7));
        half drop = (half)smoothstep(w * 1.6, w * 1.0, de);
        m = max(m, max(body, drop));
    }
    return m * nearK;
}

// Isirik krater uzakligi (1 = kenar): cene ekseni (_WoundDir.xyz) boyunca genis, dik yonde dar; puruzlu kenar.
float PrimalBiteD(float3 D, float4 wdir, float r, float seed)
{
    float el = max(wdir.w, 1.0);
    float3 ax = wdir.xyz;
    float a = dot(D, ax);
    float3 P = D - ax * a;
    float sa = sqrt(el);
    float2 q = float2(a / (r * sa), length(P) / (r / sa));
    float d = length(q);
    // yirtik kenar: iki oktav gurultu + cene yayi boyunca dis centikleri (her disin cektigi girinti)
    float n1 = PrimalVNoise(D / (r * 0.5) + seed * 17.0), n2 = PrimalVNoise(D / (r * 0.14) + seed * 5.0);
    d *= 1.0 + (n1 - 0.5) * 0.55 + (n2 - 0.5) * 0.22;
    float nT = 7.0 + floor(frac(seed * 3.7) * 4.0);
    float cell = frac(atan2(q.y, q.x) / 3.14159 * nT) - 0.5;
    float notch = saturate(1.0 - abs(cell) * 3.2);
    d -= notch * notch * 0.13 * saturate(1.0 - abs(d - 1.0) * 2.0);
    return d;
}

// Dis delikleri: iki yay (ust/alt cene) krater kenarinin hemen disinda.
float PrimalTeeth(float3 D, float4 wdir, float r, float seed)
{
    float el = max(wdir.w, 1.0);
    float3 ax = wdir.xyz;
    float a = dot(D, ax);
    float3 P = D - ax * a;
    float sa = sqrt(el);
    float2 q = float2(a / (r * sa), length(P) / (r / sa));
    float dr = length(q);
    float ang = atan2(q.y, q.x);                       // 0..pi (P uzunlugu >= 0)
    float n = 7.0 + floor(frac(seed * 3.7) * 4.0);
    float cell = frac(ang / 3.14159 * n) - 0.5;
    float ring = 1.0 - saturate(abs(dr - 1.18) / 0.1);
    float hole = saturate(1.0 - abs(cell) / 0.22) * ring;
    return smoothstep(0.35, 0.8, hole);
}

void PrimalWoundShadeG(float3 rp, inout half3 albedo, inout half wet, out half furCut, out half matt, inout half gloss, half hard, inout float hgt);

// Dinlenme konumunda yara degerlendirmesi: albedo / islaklik degisir; kurk icin kesme ve kanli kece maskesi.
void PrimalWoundShade(float3 rp, inout half3 albedo, inout half wet, out half furCut, out half matt)
{
    half g = 0; float hg = 0;
    PrimalWoundShadeG(rp, albedo, wet, furCut, matt, g, 0, hg);
}

void PrimalWoundShadeG(float3 rp, inout half3 albedo, inout half wet, out half furCut, out half matt, inout half gloss, half hard, inout float hgt)
{
    furCut = 0; matt = 0;
    int cnt = (int)_SkinState.x;
    half rot = (half)_Decay.x;
    half inf = (half)_SkinState.z;
    half bleed = (half)_SkinState.w;
    float mpr = max(_SkinState.y, 1e-5);
    float pxR = length(fwidth(rp));             // piksel basina dinlenme birimi (mip ve kenar yumusakligi)
    [loop] for (int i = 0; i < PRIMAL_MAX_WOUNDS; i++)
    {
        if (i >= cnt) break;
        float4 wp = _WoundPos[i], wd = _WoundData[i];
        float r = max(wp.w, 1e-5);
        float3 D = rp - wp.xyz;
        float L = r * 3.0, reach = _WoundRunB[i].w * 1.35 + r * 1.6;
        if (dot(D, D) > max(r * r * 9.0, reach * reach)) continue;
        half heal = (half)saturate(wd.x);
        float nz = PrimalVNoise(rp / (r * 0.3) + wd.w * 13.0);
        if (wd.y > 2.5)
        {
            // ---- kirik bacak morlugu: koyu mor merkez, sari-yesil kenar
            if (hard > 0.5h) continue;
            float d = length(D) / r * (1.0 + (nz - 0.5) * 0.5);
            half core = (half)smoothstep(0.85, 0.2, d);
            half edge = (half)(smoothstep(1.15, 0.7, d) * (1.0 - core));
            half fade = 1.0h - (half)smoothstep(0.6, 1.0, heal) * 0.7h;
            albedo = lerp(albedo, albedo * half3(0.55, 0.6, 0.35) + half3(0.08, 0.07, 0.0), edge * 0.6h * fade);
            albedo = lerp(albedo, albedo * half3(0.45, 0.25, 0.5) + half3(0.05, 0.0, 0.06), core * 0.85h * fade);
            matt = max(matt, core * 0.5h * fade);
            continue;
        }
        if (wd.y > 1.5)
        {
            // ---- goz cukuru: bos, karanlik, cokuk; kenarda dar ve duzensiz yirtik goz kapagi; tazeyken kan gozyasi
            float d = length(D) / r;
            float n2 = PrimalVNoise(D / (r * 0.13) + wd.w * 5.0), e0 = 0.64 + (nz - 0.5) * 0.12 + (n2 - 0.5) * 0.07;
            half pit = (half)smoothstep(e0 + 0.03, e0 - 0.05, d), deep = (half)smoothstep(e0 - 0.02, e0 - 0.34, d);
            float band = 0.05 + 0.15 * nz * n2 + 0.05 * nz;
            half lid = (half)(smoothstep(e0 + band, e0 + band * 0.45, d) * (1.0 - pit));
            half soft = (half)(smoothstep(e0 + 0.34, e0 + 0.05, d + (nz - 0.5) * 0.2) * (1.0 - pit));
            half h1 = (half)smoothstep(0.1, 0.3, heal), h2 = (half)smoothstep(0.45, 0.8, heal);
            albedo = lerp(albedo, albedo * lerp(half3(0.55, 0.36, 0.36), half3(0.85, 0.78, 0.76), h2), soft * 0.7h);
            albedo = lerp(albedo, lerp(lerp(half3(0.26, 0.012, 0.010), half3(0.07, 0.018, 0.012), h1), albedo * 0.45h + half3(0.36, 0.26, 0.23), h2), lid);
            albedo = lerp(albedo, lerp(lerp(half3(0.085, 0.004, 0.004), half3(0.03, 0.012, 0.009), h1), half3(0.006, 0.0015, 0.0015), deep), pit);
            gloss = lerp(gloss, 0.0h, pit);
            wet = max(wet * (1.0h - pit), (lid * 0.8h + pit * (1.0h - deep) * 0.6h) * (1.0h - h1));
            furCut = max(furCut, (half)smoothstep(0.98, 0.84, d));
            hgt += mpr * r * (0.10 * lid - 0.30 * pit);
            float2 tr = PrimalRuns(D, _WoundNrm[i].xyz, _WoundFlow[i], _WoundRunA[i], _WoundRunB[i], wd.w);
            half st = (half)tr.x * (1.0h - (half)smoothstep(0.08, 0.35, heal)) * (1.0h - pit);
            albedo = lerp(albedo, lerp(half3(0.25, 0.005, 0.006), half3(0.085, 0.014, 0.010), (half)smoothstep(0.0, 0.08, heal)), st);
            wet = max(wet, st * (1.0h - h1)); hgt += tr.y * _WoundRunB[i].z * mpr * 0.7 * st;
            matt = max(matt, st); furCut = max(furCut, st * 0.8h);      // (blood) akinti kili yatirir: kurk kabuklari ayri ayri cizmez
            continue;
        }
        if (hard > 0.5h) continue;
        if (wd.y > 0.5)
        {
            // ---- cene isirigi: dis delikleri, soyulan deri (acik alt yuz), yag bandi, kirmizi et, derinde kemik
            float d = PrimalBiteD(D, _WoundDir[i], r, wd.w);
            half crater = (half)smoothstep(1.0, 0.86, d);
            half fat = (half)(smoothstep(1.0, 0.9, d) * smoothstep(0.72, 0.84, d));
            float fl = PrimalVNoise(D / (r * 0.22) + wd.w * 7.0);
            half peel = (half)(smoothstep(1.0 + 0.28 * fl, 1.0, d) * step(0.35, fl) * (1.0 - crater));     // yirtik deri flaplari
            half stain = (half)(smoothstep(2.3, 1.0, d + (nz - 0.5) * 0.9) * (1.0 - crater));
            half smear = PrimalStreak(D, wp.xyz, r * 0.7, wd.w, r * 2.4);
            half tooth = (half)PrimalTeeth(D, _WoundDir[i], r, wd.w);
            float fib = PrimalVNoise(rp / (r * 0.08) + wd.w);
            half3 flesh = lerp(half3(0.36, 0.03, 0.03), half3(0.6, 0.11, 0.09), (half)fib);
            flesh = lerp(flesh, half3(0.2, 0.1, 0.05), rot * 0.85h);
            half3 fatC = lerp(half3(0.9, 0.8, 0.6), half3(0.5, 0.42, 0.25), rot);
            half3 peelC = lerp(half3(0.78, 0.52, 0.46), half3(0.4, 0.3, 0.22), rot);   // deri alt yuzu (pembe-beyaz)
            // derinlesince kemik (kaburga) acilir: kg arttikca krater yaricapi/derinlik buyur
            float3 fwR = dot(_WoundFwd.xyz, _WoundFwd.xyz) > 0.5 ? _WoundFwd.xyz : float3(0, 0, 1);
            float rib = sin(dot(D, fwR) / (r * 0.16) * 3.14159 + wd.w * 6.0);
            half deep = heal;                      // isirikta x = derinlik (yenen kg, PrimalWounds.Push)
            half bone = (half)(smoothstep(0.55, 0.85, rib) * smoothstep(0.75, 0.35, d)) * (0.35h + 0.65h * deep);
            half3 boneC = lerp(half3(0.88, 0.82, 0.7), half3(0.6, 0.55, 0.45), rot);
            half3 inner = lerp(flesh, boneC, bone);
            inner = lerp(inner, fatC, fat * (1.0h - bone));
            albedo = lerp(albedo, albedo * 0.45 + half3(0.18, 0.0, 0.0) * (1.0 - rot), stain * 0.85);
            albedo = lerp(albedo, half3(0.2, 0.02, 0.02) * (1.0h - rot * 0.5h), smear * (1.0h - crater) * 0.75h);
            albedo = lerp(albedo, peelC, peel * (0.55h + 0.45h * (half)nz));
            albedo = lerp(albedo, half3(0.12, 0.01, 0.01), tooth * (1.0h - crater));
            albedo = lerp(albedo, inner, crater);
            wet = max(wet, crater * (1.0 - bone) * (0.75 - rot * 0.7));
            wet = max(wet, tooth * 0.6h);
            furCut = max(furCut, max((half)smoothstep(1.3, 1.05, d), tooth));
            matt = max(matt, max(stain, smear));
        }
        else
        {
            // ---- saldiri deseni (PrimalWoundMarks): dis, pence, boynuz, topuz, toynak, mizrak, bicak
            //      taze kanli acik deri -> koyu kabuk -> acik renkli yara izi; ezik mordan sariya doner; siyrik solar
            float4 sv4 = _WoundDir[i]; float sev = sv4.w, asev = abs(sev);
            float lod = max(0.0, log2(max(pxR / r * 128.0, 1e-4)));
            float4 k = PrimalMark(D, sv4.xyz, _WoundNrm[i], r, lod);
            float open = PrimalMarkOpen(k.y, sev);
            float ee = max(0.05, pxR / (r * MARK_RANGE));
            float sd = k.x - 0.10 * smoothstep(0.35, 1.0, heal);            // iyilestikce hafif daralir, bicim kalir
            half core = (half)(smoothstep(-ee, ee, sd) * open);
            half groove = (half)(smoothstep(0.02, 0.26, sd) * open);
            half lip = (half)(smoothstep(-0.30, -0.02, sd) * open) * (1.0h - core);
            half smear = (half)(smoothstep(-1.0, -0.1, k.x + (nz - 0.5) * 0.5) * open);
            half h1 = (half)smoothstep(0.1, 0.28, heal), h2 = (half)smoothstep(0.45, 0.8, heal), young = 1.0h - (half)smoothstep(0.06, 0.4, heal);
            // ezik: kirmizimsi -> mor -> sari-yesil -> yok
            half br = (half)(k.z * lerp(0.45, 1.0, asev) * (0.85 + 0.3 * nz)) * (1.0h - (half)smoothstep(0.55, 0.85, heal));
            half3 bc = lerp(albedo * half3(0.52, 0.24, 0.27) + half3(0.018, 0.0, 0.003), albedo * half3(0.36, 0.25, 0.42) + half3(0.006, 0.0, 0.010), (half)smoothstep(0.01, 0.12, heal));
            bc = lerp(bc, albedo * half3(0.80, 0.76, 0.42), (half)smoothstep(0.28, 0.55, heal));
            albedo = lerp(albedo, bc, saturate(br) * 0.9h);
            // siyrik: yuzeysel surtme cizgileri
            half sc = (half)(k.w * saturate(asev * 1.6)) * (1.0h - (half)smoothstep(0.3, 0.62, heal));
            albedo = lerp(albedo, lerp(half3(0.30, 0.030, 0.022), half3(0.10, 0.030, 0.018), h1), sc * 0.75h);
            albedo = lerp(albedo, lerp(half3(0.16, 0.004, 0.005), half3(0.07, 0.014, 0.010), h1), smear * young * 0.62h);
            float2 rn = PrimalRuns(D, _WoundNrm[i].xyz, _WoundFlow[i], _WoundRunA[i], _WoundRunB[i], wd.w);
            half dryK = (half)smoothstep(0.02, 0.15, heal);
            half st = (half)rn.x * (1.0h - (half)smoothstep(0.3, 0.55, heal));
            albedo = lerp(albedo, lerp(lerp(half3(0.34, 0.016, 0.012), half3(0.17, 0.003, 0.004), (half)saturate(rn.y * 3.5)), half3(0.085, 0.014, 0.010), dryK), st * 0.96h);   // ince film acik, kalin yer koyu (blood)
            // enfeksiyon (iyilesmemis acik yara): kizarik sislik, sari-yesil irin kenari, koyu damarlar
            half ik = inf * (half)(1.0 - smoothstep(0.6, 0.85, heal)) * (half)step(0.0, sev);
            if (ik > 0.01h)
            {
                float rd = length(D) / r;
                half red = (half)smoothstep(1.15, 0.2, rd);
                half pus = (half)(smoothstep(-0.5, -0.2, k.x) * smoothstep(0.08, -0.06, k.x) * open) * (half)(0.6 + 0.4 * nz);
                float vn = PrimalVNoise(rp / (r * 0.45) + wd.w * 3.0), vn2 = PrimalVNoise(rp / (r * 0.2) + wd.w * 5.0);
                half vein = (half)(smoothstep(0.07, 0.0, abs(vn - 0.5)) * 0.8 + smoothstep(0.05, 0.0, abs(vn2 - 0.5)) * 0.4) * (half)smoothstep(1.9, 0.6, rd) * (1.0h - red * 0.5h);
                albedo = lerp(albedo, albedo * half3(0.62, 0.30, 0.34) + half3(0.07, 0.0, 0.012), red * ik * 0.75h);
                albedo = lerp(albedo, albedo * half3(0.45, 0.3, 0.45), saturate(vein) * ik * 0.45h);
                albedo = lerp(albedo, half3(0.5, 0.46, 0.22), pus * ik * 0.85h);
                wet = max(wet, pus * ik * 0.25h);
                matt = max(matt, red * ik * 0.6h);
            }
            half3 fresh = lerp(half3(0.34, 0.016, 0.013), half3(0.035, 0.001, 0.0015), groove * (half)k.y);       // kenarda canli et, dipte karanlik delik
            half3 scab = lerp(half3(0.10, 0.026, 0.014), half3(0.035, 0.010, 0.007), (half)nz);
            half sl = dot(albedo, half3(0.35, 0.5, 0.15));
            half3 scar = lerp(albedo, sl * half3(1.5, 0.84, 0.55), 0.25h) * (half)(1.35 + 0.35 * nz) + half3(0.050, 0.024, 0.016);      // derinin kendi renginden acik, sicak iz
            half3 wc = lerp(lerp(fresh, scab, h1), scar, h2);
            albedo = lerp(albedo, albedo * 0.5h + lerp(half3(0.13, 0.006, 0.006), half3(0.05, 0.02, 0.015), h2), lip * lerp(0.75h, 0.5h, h2));       // izde de koyu kenar kalir: desen okunur
            albedo = lerp(albedo, wc, core * lerp(1.0h, 0.82h, h2));
            wet = max(wet, max(core, smear * 0.5h) * (half)(1.0 - smoothstep(0.1, 0.35, heal)));
            wet = max(wet, st * (1.0h - dryK));
            furCut = max(furCut, (half)(smoothstep(-0.22, 0.02, k.x) * open));
            furCut = max(furCut, st * 0.8h);      // (blood) akinti icinde kil kanla yatar: kabuk kabuk ince kil gibi gorunmez
            matt = max(matt, max(max(smear * young, br * 0.35h), max(st, sc * 0.6h)));
            hgt += mpr * r * 0.7 * smoothstep(2.0, 8.0, r * 0.05 / max(pxR, 1e-6)) * (lip * 0.022 * (1.0 - h2) - groove * k.y * 0.07 * (1.0 - h1) + core * (0.016 * h1 + 0.004 * h2) - k.z * 0.012 * asev * young);
            hgt += rn.y * _WoundRunB[i].z * mpr * 0.8 * st * (1.0 - dryK * 0.7);
        }
    }
}

// Curume rengi: koyulasma, siskinlikte morarma, curumede yesilimsi gri lekeler, iskelette kurumus deri.
half3 PrimalDecayColor(half3 albedo, float3 rp)
{
    half rot = (half)_Decay.x;
    if (rot <= 0.001h) return albedo;
    float mpr = max(_SkinState.y, 1e-5);
    float sz = max(_Decay.w, 0.5);
    float n = PrimalVNoise(rp * mpr * (3.0 / sz));
    float n2 = PrimalVNoise(rp * mpr * (11.0 / sz) + 7.0);
    half lum = dot(albedo, half3(0.3, 0.59, 0.11));
    // derinin bolgesel ton farklari (kurklu/kurksuz UV adalari) curudukce tek tona yaklasir; gurultuyle yumusak gecis
    half3 even = albedo * (half)clamp(0.3 / max((float)lum, 0.04), 0.5, 2.5);
    albedo = lerp(albedo, even, smoothstep(0.15h, 0.55h, rot) * (half)(0.55 + 0.35 * n));
    lum = dot(albedo, half3(0.3, 0.59, 0.11));
    half dark = smoothstep(0.03h, 0.3h, rot) * 0.3h + smoothstep(0.3h, 0.7h, rot) * 0.25h;
    half3 c = albedo * (1.0h - dark);
    c = lerp(c, c * half3(0.82, 0.7, 0.88), smoothstep(0.08h, 0.25h, rot) * (1.0h - smoothstep(0.35h, 0.55h, rot)) * 0.8h);
    half3 green = lum * half3(0.62, 0.72, 0.5) + half3(0.03, 0.045, 0.015);
    half gk = smoothstep(0.3h, 0.6h, rot) * (half)saturate(0.45 + n * 0.9);
    c = lerp(c, green * (0.75h + 0.25h * (half)n2), gk);
    half3 dry = half3(0.2, 0.17, 0.13) * (0.8h + 0.4h * (half)n2);
    c = lerp(c, dry, smoothstep(0.72h, 0.9h, rot));
    return c;
}

// Iskelet asamasi: deri delik delik erir (icteki kemikler gorunur). Tum gecislerde ayni kesim.
void PrimalDecayClip(float3 rp)
{
    if (_Decay.x > 0.78)
    {
        float mpr = max(_SkinState.y, 1e-5);
        float sz = max(_Decay.w, 0.5);
        float n = PrimalVNoise(rp * mpr * (5.0 / sz)) * 0.7 + PrimalVNoise(rp * mpr * (17.0 / sz)) * 0.3;
        clip(n - saturate((_Decay.x - 0.78) / 0.2) * 1.05);
    }
}

// Govde + kurk + golge + derinlik icin ortak konum (yara / curume itmesi dahil). rp = uv3 (xyz dinlenme konumu, w agirlik).
float3 PrimalCreaturePosWS2(float3 positionOS, float3 normalOS, float2 uv1, float4 rp)
{
    float3 p = PrimalTuftSway(TransformObjectToWorld(positionOS), uv1);
    if (_SkinState.x > 0.5 || _Decay.w > 0.0)
        p = PrimalSkinDisplace(p, TransformObjectToWorldNormal(normalOS), rp);
    return p;
}

#endif
