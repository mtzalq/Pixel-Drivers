#version 330 core

layout(location = 0) in vec2 aPos;
layout(location = 1) in vec4 aColor;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;

out vec4 vColor;

void main()
{
    // All transformation happens here, in the vertex shader.
    gl_Position = uProjection * uView * uModel * vec4(aPos, 0.0, 1.0);
    vColor = aColor;
}
