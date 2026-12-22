// Copyright 2026 Takuto Nakamura
//
//    Licensed under the Apache License, Version 2.0 (the "License");
//    you may not use this file except in compliance with the License.
//    You may obtain a copy of the License at
//
//        http://www.apache.org/licenses/LICENSE-2.0
//
//    Unless required by applicable law or agreed to in writing, software
//    distributed under the License is distributed on an "AS IS" BASIS,
//    WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
//    See the License for the specific language governing permissions and
//    limitations under the License.

namespace RunCat365
{
    // Maps memory load (0-100 %) to the runner's body color:
    // green at 0 %, yellow at 50 %, red at 100 %, getting more saturated and
    // brighter as the load rises. The load is quantized to 5 % steps so the
    // icon set is only rebuilt when the color visibly changes.
    internal static class MemoryColor
    {
        private const int STEP_PERCENT = 5;
        private const float MIN_SATURATION = 0.55f;
        private const float MIN_VALUE = 0.80f;

        internal static int Quantize(uint memoryLoad)
        {
            var load = (int)Math.Min(100u, memoryLoad);
            return (int)Math.Round(load / (double)STEP_PERCENT) * STEP_PERCENT;
        }

        internal static Color FromLoad(uint memoryLoad)
        {
            var ratio = Quantize(memoryLoad) / 100f;
            var hue = 120f * (1f - ratio);
            var saturation = MIN_SATURATION + (1f - MIN_SATURATION) * ratio;
            var value = MIN_VALUE + (1f - MIN_VALUE) * ratio;
            return FromHsv(hue, saturation, value);
        }

        private static Color FromHsv(float hue, float saturation, float value)
        {
            var c = value * saturation;
            var x = c * (1f - Math.Abs(hue / 60f % 2f - 1f));
            var m = value - c;
            var (r, g, b) = hue switch
            {
                < 60f => (c, x, 0f),
                < 120f => (x, c, 0f),
                _ => (0f, c, x),
            };
            return Color.FromArgb(
                (int)Math.Round((r + m) * 255f),
                (int)Math.Round((g + m) * 255f),
                (int)Math.Round((b + m) * 255f)
            );
        }
    }
}
