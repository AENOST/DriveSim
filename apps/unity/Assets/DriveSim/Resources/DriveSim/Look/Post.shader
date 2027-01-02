// The finished picture (LookCamera.cs), after everything is drawn:
//   0 ambient occlusion from the depth, 1 its blur; 2 volumetric fog, marched from the eye, 3 its blur;
//   4 what is brighter than white, 5 and 6 the bloom going down and up; 7 everything together, motion blur at speed, ACES filmic tone mapping.
// The game is drawn in gamma colours. Light adds up right only in linear ones, so passes 4-7 work in linear.
Shader "Hidden/DriveSim/Post"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "DriveSimLook.cginc"
    sampler2D _MainTex, _AO, _Fog, _Bloom; float4 _MainTex_TexelSize, _Fog_TexelSize;
    sampler2D_float _CameraDepthTexture;
    float4 _RayX, _RayY, _RayZ;      // the camera's right, up and forward, right and up as long as half the picture at 1 m
    float4 _Tan;                     // xy half the picture at 1 m, zw this pass's pixel
    float4 _Step;                    // blur direction in uv
    float4 _FogColour, _FogSun, _FogSunDir, _FogShape;   // shape: x thickness per metre, y height it thins out over, z how patchy, w furthest metres
    float _Fine;                     // 1 = there is volumetric fog
    float4 _Grade;                   // x exposure, y bloom, z bloom threshold, w occlusion
    float4x4 _Before, _ToCar;        // where a place in the world was on the picture a moment ago; and where it is in the learner's car
    float4 _Film;                    // the look of a film: x how much of it, y how strongly the glow of lamps is drawn out sideways, z how dark the corners get
    float4 _CarMid, _CarHalf, _Blur; // the car as a box; blur: x how much, 0 = none, y the longest smear, share of the picture

    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 up : TEXCOORD1; };
    v2f vert (appdata_img v)
    {
        v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = o.up = v.texcoord.xy;
        #if UNITY_UV_STARTS_AT_TOP
        if (_MainTex_TexelSize.y < 0) o.up.y = 1.0 - o.up.y;   // the camera's picture can come upside down, the others do not
        #endif
        return o;
    }
    float Depth(float2 uv) { return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0))); }
    // The place and its depth must be of the same pixel. This pass is half as big as the picture, so its own pixels lie between four
    // of the depth's, and which one was read changed line by line: slanting surfaces close by got stripes. The 0.25 settles it.
    float3 ViewPos(float2 uv) { uv = (floor(uv / _Tan.zw + 0.25) + 0.5) * _Tan.zw; return float3((uv * 2.0 - 1.0) * _Tan.xy, 1.0) * Depth(uv); }
    float Dither(float2 px) { return frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715)))); }

    // ---- 0: how much of the open sky each spot sees. Two sizes at once: tight creases and the space under a car.
    float4 fragAO (v2f i) : SV_Target
    {
        float3 p = ViewPos(i.up); if (p.z > 90.0) return 1.0;
        float2 e = _Tan.zw;
        float3 l = p - ViewPos(i.up - float2(e.x, 0)), r = ViewPos(i.up + float2(e.x, 0)) - p, d = p - ViewPos(i.up - float2(0, e.y)), u = ViewPos(i.up + float2(0, e.y)) - p;
        float3 n = normalize(cross(abs(l.z) < abs(r.z) ? l : r, abs(d.z) < abs(u.z) ? d : u)); if (dot(n, p) > 0) n = -n;
        float R = lerp(0.07, 0.85, saturate((p.z - 0.6) / 5.0)), turn = Dither(i.pos.xy) * 6.2831853, sum = 0;
        float2 reach = min(R / (p.z * _Tan.xy) * 0.5, 0.10);
        const int N = 12;
        [unroll] for (int k = 0; k < N; k++)
        {
            float a = (k + 0.5) / N, t = turn + k * 2.3999632;
            float3 v = ViewPos(i.up + float2(cos(t), sin(t)) * reach * a * a) - p;
            float d2 = dot(v, v), close = saturate(1.0 - d2 / (R * R));
            sum += max(0.0, dot(v, n) - 0.0015 * p.z - 0.02 * R) / (sqrt(d2) + 0.02 * R) * close;
        }
        float ao = saturate(1.0 - 2.1 * sum / N);
        return lerp(ao, 1.0, saturate((p.z - 45.0) / 45.0));
    }

    // ---- 1 and 3: a blur that does not cross an edge in the depth
    float4 fragSoften (v2f i) : SV_Target
    {
        float z = Depth(i.uv); float4 c = tex2D(_MainTex, i.uv); float w = 1.0;
        [unroll] for (int k = -3; k <= 3; k++)
        {
            if (k == 0) continue;
            float2 uv = i.uv + _Step.xy * k; float g = exp(-k * k * 0.16) * saturate(1.0 - abs(Depth(uv) - z) / (0.04 * z + 0.02));
            c += tex2Dlod(_MainTex, float4(uv, 0, 0)) * g; w += g;
        }
        return c / w;
    }

    // ---- 2: rgb the light the fog sends to the eye, a how much of what is behind it still shows
    float FogAt(float3 p)
    {
        float n = DSNoise3(p.xzy * float3(0.055, 0.055, 0.11) + float3(_Time.y * 0.10, _Time.y * 0.04, 0)) * 0.65 + DSNoise3(p.xzy * 0.21 + float3(_Time.y * 0.21, 0, 3)) * 0.35;
        return _FogShape.x * exp(-max(p.y, 0.0) / _FogShape.y) * lerp(1.0, smoothstep(0.18, 0.80, n) * 2.0, _FogShape.z);
    }
    float4 fragFog (v2f i) : SV_Target
    {
        float2 s = i.up * 2.0 - 1.0; float3 ray = _RayZ.xyz + _RayX.xyz * s.x + _RayY.xyz * s.y; float z = Depth(i.up), len = length(ray);
        float3 dir = ray / len; float all = z * len, reach = min(all, _FogShape.w);
        float c = dot(dir, _FogSunDir.xyz), haze = 0.36 / pow(abs(1.64 - 1.6 * c), 1.5);   // fog glows towards the sun
        float3 day = _FogColour.rgb + _FogSun.rgb * haze, sum = 0; float T = 1.0, last = 0.0, j = Dither(i.pos.xy);
        const int N = 18; int lamps = min((int)_DSLampColour.w, 10);
        [loop] for (int k = 0; k < N; k++)
        {
            float t1 = reach * pow((k + 1.0) / N, 1.6), t = lerp(last, t1, j); float3 p = _WorldSpaceCameraPos + dir * t;
            float thick = FogAt(p), part = 1.0 - exp(-thick * (t1 - last)); last = t1;
            float3 light = day;
            if (_DSWeather.z > 0)
            {
                float glow = 0;
                [loop] for (int q = 0; q < 10; q++)
                {
                    if (q >= lamps) break;
                    float3 v = _DSLamp[q].xyz - p; float d2 = dot(v, v); glow += _DSLamp[q].w * (0.35 + 0.65 * saturate(v.y * rsqrt(d2 + 0.01))) / (d2 + 0.6);
                }
                float3 l; light += _DSLampColour.rgb * glow * 2.6 + float3(1.0, 0.95, 0.86) * DSHeadBeam(p, l) * 0.35;
            }
            sum += T * part * light; T *= 1.0 - part;
        }
        // Beyond the last step: the rest of the way in one go, thinning with height.
        float rest = max(all - reach, 0.0), y0 = max(_WorldSpaceCameraPos.y + dir.y * reach, 0.0), up = max(dir.y, 0.0) / _FogShape.y;
        float tau = _FogShape.x * exp(-y0 / _FogShape.y) * (up > 1e-4 ? (1.0 - exp(-up * rest)) / up : rest), end = exp(-min(tau, 30.0));
        return float4(sum + T * (1.0 - end) * day, T * end);
    }

    // The fog is half as big as the picture. At an edge, take it from the side of the edge this pixel is on, or thin things
    // get steps along them.
    float4 FogFine(float2 uv)
    {
        float z = Depth(uv); float2 p = uv * _Fog_TexelSize.zw - 0.5, f = frac(p), at = (floor(p) + 0.5) * _Fog_TexelSize.xy; float4 sum = 0; float w = 0;
        [unroll] for (int k = 0; k < 4; k++)
        {
            float2 o = float2(k & 1 ? 1 : 0, k & 2 ? 1 : 0), u = at + o * _Fog_TexelSize.xy, b = lerp(1.0 - f, f, o);
            float g = (b.x * b.y + 0.02) / (0.02 + abs(Depth(u) - z) / z); sum += tex2Dlod(_Fog, float4(u, 0, 0)) * g; w += g;
        }
        return sum / w;
    }

    // ---- 4: the picture so reach, in linear light, and of that what is brighter than white
    // At speed: the picture smeared the way each place has moved across it while the shutter was open. Worked out from the depth and
    // where the camera was. The learner's own car rides along, so what lies inside its box, cabin and all, stays sharp.
    bool InCar(float2 up, float z)
    {
        float2 s = up * 2.0 - 1.0; float3 wp = _WorldSpaceCameraPos + (_RayZ.xyz + _RayX.xyz * s.x + _RayY.xyz * s.y) * z;
        float3 d = abs(mul(_ToCar, float4(wp, 1)).xyz - _CarMid.xyz) - _CarHalf.xyz; return max(d.x, max(d.y, d.z)) < 0.0;
    }
    float3 Moving(float2 uv, float2 up)
    {
        float3 c = max(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb, 0.0); float z = Depth(up); if (InCar(up, z)) return c;
        float2 s = up * 2.0 - 1.0; float3 wp = _WorldSpaceCameraPos + (_RayZ.xyz + _RayX.xyz * s.x + _RayY.xyz * s.y) * z;
        float4 was = mul(_Before, float4(wp, 1)); if (was.w < 0.05) return c;
        float2 go = (up - (was.xy / was.w * 0.5 + 0.5)) * _Blur.x; float far = length(go); if (far < 0.0007) return c;
        go *= min(1.0, _Blur.y / far); float flip = _MainTex_TexelSize.y < 0 ? -1.0 : 1.0, w = 1.0, j = Dither(up / _Tan.zw) - 0.5;
        const int N = 8;
        [unroll] for (int k = 0; k < N; k++)
        {
            float2 o = go * ((k + 0.5 + j) / N - 0.5), at = up + o; float there = Depth(at);
            float g = any(abs(at - 0.5) > 0.5) || there < z * 0.6 && InCar(at, there) ? 0.0 : 1.0;   // the car must not bleed into the road
            c += min(max(tex2Dlod(_MainTex, float4(uv + o * float2(1.0, flip), 0, 0)).rgb, 0.0), 6.0) * g; w += g;
        }
        return c / w;
    }

    float3 Compose(float2 uv, float2 up, float fine)
    {
        float3 c = fine > 0 && _Blur.x > 0 ? Moving(uv, up) : max(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb, 0.0);
        c *= lerp(1.0, tex2Dlod(_AO, float4(up, 0, 0)).r, _Grade.w);
        float4 f = fine > 1 ? FogFine(up) : tex2Dlod(_Fog, float4(up, 0, 0));
        return pow(min(c * f.a + f.rgb, 12.0), 2.2);
    }
    float4 fragBright (v2f i) : SV_Target
    {
        float3 sum = 0; float w = 0;
        [unroll] for (int k = 0; k < 4; k++)
        {
            float2 o = float2(k & 1 ? 1 : -1, k & 2 ? 1 : -1) * _MainTex_TexelSize.xy, ou = float2(o.x, _MainTex_TexelSize.y < 0 ? -o.y : o.y);
            float3 c = Compose(i.uv + o, i.up + ou, 0); float b = max(c.r, max(c.g, c.b)), soft = clamp(b - _Grade.z + 0.35, 0.0, 0.7); soft = soft * soft / 1.4;
            float g = 1.0 / (1.0 + b); sum += c * max(soft, b - _Grade.z) / max(b, 1e-4) * g; w += g;   // one hot pixel must not flicker
        }
        return float4(sum / w, 1);
    }
    float4 fragDown (v2f i) : SV_Target
    {
        float2 e = _MainTex_TexelSize.xy;
        return 0.5 * tex2D(_MainTex, i.uv) + 0.125 * (tex2D(_MainTex, i.uv + e) + tex2D(_MainTex, i.uv - e) + tex2D(_MainTex, i.uv + float2(e.x, -e.y)) + tex2D(_MainTex, i.uv + float2(-e.x, e.y)));
    }
    float4 fragUp (v2f i) : SV_Target   // added onto the size above
    {
        float2 e = _MainTex_TexelSize.xy * 0.75;
        return 0.25 * (tex2D(_MainTex, i.uv + e) + tex2D(_MainTex, i.uv - e) + tex2D(_MainTex, i.uv + float2(e.x, -e.y)) + tex2D(_MainTex, i.uv + float2(-e.x, e.y)));
    }

    // ---- 7: ACES filmic tone mapping, Stephen Hill's fit of the reference curve (RRT and sRGB output)
    float3 Aces(float3 c)
    {
        c = float3(dot(c, float3(0.59719, 0.35458, 0.04823)), dot(c, float3(0.07600, 0.90834, 0.01566)), dot(c, float3(0.02840, 0.13383, 0.83777)));
        c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
        return saturate(float3(dot(c, float3(1.60475, -0.53108, -0.07367)), dot(c, float3(-0.10208, 1.10813, -0.00605)), dot(c, float3(-0.00327, -0.07276, 1.07602))));
    }
    // Graded as a film is: cool shadows and warm light, a little more contrast, corners that fall off. Red, yellow and green keep their
    // colour, as a learner has to tell signs and traffic lights apart, and the darkest parts are not pressed down to black.
    float3 Film(float3 c, float2 up)
    {
        float y = dot(c, float3(0.299, 0.587, 0.114)), strong = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
        float3 g = lerp(c, c * c * (3.0 - 2.0 * c), 0.50 * smoothstep(0.04, 0.35, y));
        float3 tone = lerp(float3(-0.034, 0.006, 0.044), float3(0.062, 0.018, -0.052), smoothstep(0.12, 0.72, y)) * (1.0 - smoothstep(0.25, 0.60, strong));
        g += tone * smoothstep(0.0, 0.10, y);
        float2 d = (up - 0.5) * float2(1.0, 0.85); g *= 1.0 - _Film.z * smoothstep(0.16, 0.62, dot(d, d) * 1.35);
        return lerp(c, saturate(g), _Film.x);
    }
    float4 fragFinal (v2f i) : SV_Target
    {
        float3 glow = tex2D(_Bloom, i.up).rgb, c = Compose(i.uv, i.up, 1.0 + _Fine) + glow * _Grade.y;
        if (_Film.y > 0)
        {
            // A wide film lens draws bright lamps out into thin lines.
            float3 line_ = 0; float shift = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715)))) - 0.5; [unroll] for (int k = 1; k <= 14; k++) { float o = (k + shift) * 0.0075, w = 1.0 - k / 15.0; line_ += (tex2Dlod(_Bloom, float4(i.up + float2(o, 0), 0, 0)).rgb + tex2Dlod(_Bloom, float4(i.up - float2(o, 0), 0, 0)).rgb) * w * w; }
            c += max(line_ / 9.0 - 0.10, 0.0) * float3(0.75, 0.90, 1.15) * _Film.y;
        }
        c = Film(pow(Aces(c * _Grade.x), 1.0 / 2.2), i.up);
        return float4(c + (Dither(i.pos.xy) - 0.5) / 255.0, 1);   // half a step of noise, or slow gradients show as bands
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragAO
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragSoften
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFog
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragSoften
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBright
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDown
            #pragma target 3.0
            ENDCG }
        Pass { Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUp
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFinal
            #pragma target 3.0
            ENDCG }
    }
    FallBack Off
}
