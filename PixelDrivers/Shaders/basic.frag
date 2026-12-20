#version 330 core

in vec4 vColor;
uniform float uRoundPoints;
out vec4 FragColor;

void main()
{
    // GL points are square sprites; discard corners for round dots.
    if (uRoundPoints > 0.5 && length(gl_PointCoord - vec2(0.5)) > 0.5)
        discard;
    FragColor = vColor;
}
