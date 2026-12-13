#ifndef NEON_FACADE_WINDOW_PANE_INCLUDED
#define NEON_FACADE_WINDOW_PANE_INCLUDED

// Both far-window meshes use the same glass and interior. The rear wall
// shifts behind a fixed mullion and blind as the observer passes a room.
half3 NeonWindowPane(float2 uv, half aa, half seed, half lit, half alongPane,
    half facing, half3 skyTint, half night)
{
    half backX = saturate(uv.x - .12h*alongPane/max(.35h,facing));
    half cabinet = smoothstep(.16h-aa,.16h+aa,backX) * (1-smoothstep(.39h-aa,.39h+aa,backX)) *
                   (1-smoothstep(.30h-aa,.30h+aa,uv.y));
    half blindHeight = .75h-seed*.41h;
    half blind = smoothstep(blindHeight-aa,blindHeight+aa,uv.y)*step(.57h,frac(seed*9.7h));
    half3 interior = lerp(half3(.12,.069,.028),half3(.56,.33,.13),uv.y);
    interior *= lerp(half3(2.65,2.45,1.95),half3(1.55,2.50,3.6),step(.83h,frac(seed*19.17)));
    interior *= (1-.49h*cabinet)*(1-.62h*blind);
    half grazing = 1-saturate(facing);
    return lerp(skyTint*lerp(1,.34h,night),interior,lit) + skyTint*(.11h+.42h*grazing*grazing)*night;
}
#endif
