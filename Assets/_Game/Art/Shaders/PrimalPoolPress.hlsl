#ifndef PRIMAL_POOL_PRESS_INCLUDED
#define PRIMAL_POOL_PRESS_INCLUDED
// (blood r15b) Kan golunun icinde kalan cimen yapraklari kanla yere yatar: gol yuzeyinden disari kil gibi cikmaz.
// PrimalLiquid.Pools her kare kameraya en yakin 8 golun kalinlik alanini (r: mm) ve zemin yuksekligini (g: m, golun O.y'sine gore)
// _PrimalPoolAtlas'a (8 x 64 hucre yan yana) yazar. mask: vertex alfa (0 kok, 1 yaprak ucu; PrimalLowPolyLit ruzgar maskesi). _WindStrength o shader'in CBUFFER'indan.
TEXTURE2D(_PrimalPoolAtlas); SAMPLER(sampler_PrimalPoolAtlas);
float4 _PrimalPoolRect[8];      // x0, z0 (dunya), 1/kenar, O.y
float _PrimalPoolN;

float3 PrimalPoolPress(float3 p, half mask)
{
    if (_PrimalPoolN < 0.5 || mask < 0.02 || _WindStrength < 0.5) return p;     // (c15r2) yapragin koku disinda butun koseler (orta koseler dik kaliyordu); calilar/agaclar degil     // (c15) yalniz yaprak ucu (cicek tacinin kosesi ayri ayri inip gerilmesin)     // yalniz ruzgarli bitki (cimen); kaya / govde degil
    [loop] for (int i = 0; i < 8; i++)
    {
        if (i >= (int)_PrimalPoolN) break;
        float4 r = _PrimalPoolRect[i];
        float2 uv = (p.xz - r.xy) * r.z;
        if (uv.x <= 0.01 || uv.y <= 0.01 || uv.x >= 0.99 || uv.y >= 0.99) continue;
        float2 c = SAMPLE_TEXTURE2D_LOD(_PrimalPoolAtlas, sampler_PrimalPoolAtlas, float2((i + uv.x) / 8.0, uv.y), 0).rg;
        float gy = r.w + c.y, above = p.y - gy;
        if (c.y < -50.0 || above > 0.9) continue;
        float k = saturate((c.x - 0.02) / 0.15) * saturate((above - 0.01) / 0.04) * 1.0;
        p.y = lerp(p.y, gy - 0.02 - 0.03 * mask, k);        // (c15r2) bitki golun altina yatar (kenar disinda gorunmez)        // (c15) yaprak ucu golun yuzeyinin altina yatar (akis zemini gercek zeminden biraz farkli olabilir)
        return p;
    }
    return p;
}
#endif
