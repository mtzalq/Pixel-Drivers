#version 330 core

in vec4 vColor;
uniform float uRoundPoints;
// Layer 13 day/night: uNightMix 0 = day, 1 = night (animated over a
// few seconds, never an instant flip). uNightExempt shields a draw
// from the tint: HUD/signals/glow stay readable, cars/pedestrians
// darken only partly, the city darkens fully.
uniform float uNightMix;
uniform float uNightExempt;
out vec4 FragColor;

void main()
{
    // GL points are square sprites; discard corners for round dots.
    if (uRoundPoints > 0.5 && length(gl_PointCoord - vec2(0.5)) > 0.5)
        discard;
    // Night version of a colour: dark blue-grey, keeping hue order so
    // roofs/roads/markings still separate from each other.
    vec3 night = vColor.rgb * vec3(0.30, 0.37, 0.56)
               + vec3(0.012, 0.022, 0.048);
    float amount = clamp(uNightMix, 0.0, 1.0)
                 * (1.0 - clamp(uNightExempt, 0.0, 1.0));
    FragColor = vec4(mix(vColor.rgb, night, amount), vColor.a);
}
