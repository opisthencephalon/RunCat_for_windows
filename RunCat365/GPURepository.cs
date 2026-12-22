// Copyright 2025 Takuto Nakamura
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

using RunCat365.Properties;
using System.Diagnostics;

namespace RunCat365
{
    struct GPUInfo
    {
        internal float Average { get; set; }
        internal float Maximum { get; set; }
    }

    internal static class GPUInfoExtension
    {
        internal static string GetDescription(this GPUInfo gpuInfo)
        {
            return $"{Strings.SystemInfo_GPU}: {gpuInfo.Maximum:f1}%";
        }

        internal static List<string> GenerateIndicator(this GPUInfo gpuInfo)
        {
            var resultLines = new List<string>
            {
                TreeFormatter.CreateRoot($"{Strings.SystemInfo_GPU}:"),
                TreeFormatter.CreateNode($"{Strings.SystemInfo_Average}: {gpuInfo.Average:f1}%", false),
                TreeFormatter.CreateNode($"{Strings.SystemInfo_Maximum}: {gpuInfo.Maximum:f1}%", true)
            };
            return resultLines;
        }
    }

    // Reads every "GPU Engine" instance with one ReadCategory() call per update.
    // The "GPU Engine" category has one instance per process and engine (hundreds
    // on a typical desktop). Keeping one PerformanceCounter per instance and calling
    // NextValue() on each costs a separate PDH query per instance every second,
    // which measured at ~300 ms of CPU time per update on a machine with 172 3D
    // instances. A single category snapshot costs a few milliseconds.
    internal sealed class GPUEngineSampler
    {
        private const string CATEGORY_NAME = "GPU Engine";
        private const string COUNTER_NAME = "Utilization Percentage";
        private const string ENGINE_TYPE_FILTER = "engtype_3D";

        private readonly PerformanceCounterCategory category;
        private Dictionary<string, CounterSample> previousSamples = new(StringComparer.Ordinal);

        private GPUEngineSampler(PerformanceCounterCategory category)
        {
            this.category = category;
        }

        internal static GPUEngineSampler? TryCreate()
        {
            try
            {
                if (!PerformanceCounterCategory.Exists(CATEGORY_NAME)) return null;
                var sampler = new GPUEngineSampler(new PerformanceCounterCategory(CATEGORY_NAME));
                // Prime the baseline so the first Update() can compute deltas.
                return sampler.TryTakeSnapshot(out var samples) && 0 < samples.Count
                    ? sampler.WithBaseline(samples)
                    : null;
            }
            catch (Exception exception) when (IsExpectedCounterException(exception))
            {
                Debug.WriteLine($"GPUEngineSampler.TryCreate failed: {exception.Message}");
                return null;
            }
        }

        private GPUEngineSampler WithBaseline(Dictionary<string, CounterSample> samples)
        {
            previousSamples = samples;
            return this;
        }

        // Returns one utilization value per 3D engine instance that existed in both
        // the previous and the current snapshot. Instances that appear or disappear
        // between snapshots are handled implicitly, so no periodic refresh is needed.
        internal List<float> ReadValues()
        {
            if (!TryTakeSnapshot(out var currentSamples)) return [];

            var values = new List<float>(currentSamples.Count);
            foreach (var (instanceName, currentSample) in currentSamples)
            {
                if (!previousSamples.TryGetValue(instanceName, out var previousSample)) continue;
                values.Add(CounterSample.Calculate(previousSample, currentSample));
            }
            previousSamples = currentSamples;
            return values;
        }

        private bool TryTakeSnapshot(out Dictionary<string, CounterSample> samples)
        {
            samples = new Dictionary<string, CounterSample>(StringComparer.Ordinal);
            try
            {
                var collection = category.ReadCategory()[COUNTER_NAME];
                if (collection is null) return false;
                foreach (InstanceData instanceData in collection.Values)
                {
                    var instanceName = instanceData.InstanceName;
                    if (!instanceName.Contains(ENGINE_TYPE_FILTER, StringComparison.Ordinal)) continue;
                    samples[instanceName] = instanceData.Sample;
                }
                return true;
            }
            catch (Exception exception) when (IsExpectedCounterException(exception))
            {
                Debug.WriteLine($"GPUEngineSampler.ReadCategory failed: {exception.Message}");
                return false;
            }
        }

        internal void Close()
        {
            previousSamples.Clear();
        }

        private static bool IsExpectedCounterException(Exception exception)
        {
            return exception is InvalidOperationException
                or System.ComponentModel.Win32Exception
                or UnauthorizedAccessException;
        }
    }

    internal class GPURepository
    {
        private const int GPU_INFO_LIST_LIMIT_SIZE = 5;

        private readonly GPUEngineSampler? counters;
        private readonly List<GPUInfo> gpuInfoList = [];

        internal bool IsAvailable => counters is not null;

        internal GPURepository()
        {
            counters = GPUEngineSampler.TryCreate();
        }

        internal void Update()
        {
            if (counters is null) return;

            var values = counters.ReadValues();
            if (values.Count == 0) return;

            var gpuInfo = new GPUInfo
            {
                Average = Math.Min(100, values.Average()),
                Maximum = Math.Min(100, values.Max())
            };

            gpuInfoList.Add(gpuInfo);
            if (GPU_INFO_LIST_LIMIT_SIZE < gpuInfoList.Count)
            {
                gpuInfoList.RemoveAt(0);
            }
        }

        internal GPUInfo? Get()
        {
            if (counters is null || gpuInfoList.Count == 0) return null;

            return new GPUInfo
            {
                Average = gpuInfoList.Average(x => x.Average),
                Maximum = gpuInfoList.Max(x => x.Maximum)
            };
        }

        internal void Close()
        {
            counters?.Close();
        }
    }
}
