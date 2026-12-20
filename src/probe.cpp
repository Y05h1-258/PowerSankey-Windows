#include "sensors.h"
int main()
{
    Sensors s;
    s.discover();
    s.inspect();
    printf("PC %ls CPU %ls Integrated %ls Dedicated %ls trusted=%d nvidia=%d other=%d\n",
           s.machine.pc.c_str(), s.machine.cpu.c_str(), s.machine.integrated.c_str(), s.machine.gpu.c_str(),
           s.machine.reliable, s.machine.nvidia, s.machine.other);
    for (auto &e : s.channels)
        for (auto &n : e->names)
            printf("EMI %ls\n", n.c_str());
    for (int i = 0; i < 15; i++)
    {
        auto start = mono();
        auto a = s.sample();
        printf("ms %.2f  cpu %.3f  core %.3f  igpu %.3f  gpu %.3f (%d) %u mW D%d AC%d %d%% %.2fV %.3fW "
               "%.3f/%.3f Wh\n",
               (mono() - start) * 1000, a.cpu, a.cores, a.igpu, a.gpu, a.gpuMode, s.nv.mw, s.nv.state() - 1,
               a.ac, a.percent, a.voltage, a.battery, a.capacity, a.full);
        if (!i)
            for (auto &e : s.channels)
                for (auto &v : e->last)
                    printf("  %llu %llu\n", v.AbsoluteTime, v.AbsoluteEnergy);
        fflush(stdout);
        Sleep(1000);
    }
}
