namespace Sufficit.Graphics.WebGpu;

internal static partial class WgslShaders
{
    /// <summary>Rain streaks generated on the GPU: no buffers, one instance per drop in a box that follows the camera.</summary>
    internal static string Rain => field ??= Common + """
        struct RainOut { @builtin(position) clip: vec4f, @location(0) side: f32, @location(1) along: f32, @location(2) light: vec3f };

        fn hash3(n: u32) -> vec3f {
          var x = n * 747796405u + 2891336453u;
          x = ((x >> ((x >> 28u) + 4u)) ^ x) * 277803737u;
          let a = (x >> 22u) ^ x;
          let b = a * 1664525u + 1013904223u;
          let c = b * 1664525u + 1013904223u;
          return vec3f(f32(a & 0xFFFFu), f32(b & 0xFFFFu), f32(c & 0xFFFFu)) / 65535.0;
        }

        @vertex fn vsRain(@builtin(vertex_index) vertex: u32, @builtin(instance_index) drop: u32) -> RainOut {
          let box = vec3f(28.0, 18.0, 28.0);
          let speed = g.weather.w;                          // terminal velocity of a raindrop, about 9 m/s
          let wind = g.wind.xyz * gust(g.cameraPos.xyz);
          let velocity = vec3f(wind.x, -speed, wind.z);
          let seed = hash3(drop);
          // Each drop loops through the box; wrapping around the camera keeps the density constant while moving.
          let t = g.wind.w * (0.85 + seed.x * 0.3);
          let local = fract(seed + velocity * t / box) * box - box * 0.5;
          let center = g.cameraPos.xyz + local;
          let dir = normalize(velocity);
          let length = speed * 0.022;                       // motion blur over about 1/45 s
          let toCamera = normalize(g.cameraPos.xyz - center);
          let side = normalize(cross(dir, toCamera)) * 0.0045;
          let corners = array(vec2f(-1.0, 0.0), vec2f(1.0, 0.0), vec2f(-1.0, 1.0), vec2f(-1.0, 1.0), vec2f(1.0, 0.0), vec2f(1.0, 1.0));
          let c = corners[vertex];
          let world = center + side * c.x - dir * (c.y * length);
          var out: RainOut;
          out.clip = g.viewProj * vec4f(world, 1.0);
          out.side = c.x;
          out.along = c.y;
          // Lit by the sky, slightly brighter towards the sun.
          var light = mix(g.groundColor.rgb, g.skyColor.rgb, 0.8);
          if (g.ibl.z > 0.5) { light = irradianceSH(vec3f(0.0, 1.0, 0.0)) * g.ibl.x; }
          if (u32(g.params.z) > 0u && g.lights[0].position.w == 0.0) { light += g.lights[0].color.rgb * 0.08; }
          out.light = light;
          return out;
        }

        @fragment fn fsRain(in: RainOut) -> @location(0) vec4f {
          let edge = 1.0 - abs(in.side);
          let alpha = edge * edge * sin(in.along * 3.14159) * 0.35 * clamp(g.weather.x * 1.5, 0.3, 1.0);
          return vec4f(in.light * 0.9, alpha);
        }
        """;
}
