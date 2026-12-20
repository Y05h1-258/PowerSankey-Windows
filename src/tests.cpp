#include "engine.h"
#include <cassert>
using namespace ps;
void checkClose(double a, double b)
{
    if (!(std::abs(a - b) < 1e-7))
    {
        printf("expected %.9f got %.9f\n", b, a);
        abort();
    }
}
int main()
{
    Config c;
    c.price = 7000;
    Reading r{};
    r.ac = 1;
    r.cpu = 28;
    r.cores = 17;
    r.igpu = 8;
    r.gpu = 5;
    r.gpuMode = 1;
    r.battery = 0;
    auto f = model(r, c, 10000);
    checkClose(f.load, 45);
    checkClose(f.wall, 50);
    Summary hour;
    for (int n = 1; n <= 1800; n++)
    {
        Frame g = f;
        g.time += 2000;
        hour.add(contribution(f, g, 2, c));
        f = g;
    }
    checkClose(hour.seconds, 3600);
    checkClose(hour.loadWh, 45);
    checkClose(hour.wallWh, 50);
    checkClose(hour.cost, .03500);
    checkClose(hour.cpuWh, 28);
    checkClose(hour.gpuWh, 5);
    checkClose(hour.acSecs, 3600);
    printf("PASS 1 hour 45 W load 50 W wall = 0.050 kWh, CNY 0.03500. Package not double-counted.\n");
    r.battery = 18;
    auto charged = model(r, c, 10000);
    checkClose(charged.adapter, 65);
    checkClose(charged.wall, 65 / .90);
    r.battery = -9;
    auto hybrid = model(r, c, 10000);
    checkClose(hybrid.wall, 40);
    r.ac = 0;
    r.battery = -50;
    auto battery = model(r, c, 10000);
    checkClose(battery.load, 50);
    checkClose(battery.other, 17);
    checkClose(battery.wall, 0);
    auto d = contribution(battery, battery, 2, c);
    checkClose(d.batteryWh, 50 * 2. / 3600);
    checkClose(d.cost, 0);
    checkClose(contribution(charged, battery, 2, c).wallSecs, 0);
    r.battery = -10;
    auto mismatch = model(r, c, 10000);
    assert(!isfinite(mismatch.other));
    checkClose(mismatch.load, 10);
    r.battery = NAN;
    auto offline = model(r, c, 10000);
    assert(offline.kind == 3);
    checkClose(offline.wall, 0);
    r.ac = 1;
    auto noRate = model(r, c, 10000);
    assert(noRate.kind == 4 && !isfinite(noRate.wall));
    r.battery = 0;
    r.gpu = NAN;
    r.gpuMode = 0;
    auto lost = model(r, c, 10000);
    assert(!isfinite(lost.wall) && !isfinite(lost.load));
    checkClose(contribution(f, lost, 1, c).wallSecs, 0);
    r.gpuMode = 3;
    checkClose(model(r, c, 10000).load, 40);
    printf("PASS charging, hybrid, battery-only, mismatched sensors, missing data, D3 and AC transitions.\n");
    assert(!validInterval(3600, 10000, 3610000, 2) && !validInterval(1, 10000, 33000, 2) &&
           !validInterval(1, 10000, 9000, 2));
    assert(validInterval(2, 10000, 12000, 2) == 2);
    printf("PASS long gaps, rollback, sleep and clock jumps.\n");
    tm dt{};
    dt.tm_year = 126;
    dt.tm_mon = 11;
    dt.tm_mday = 31;
    dt.tm_hour = 23;
    dt.tm_min = 59;
    dt.tm_sec = 59;
    dt.tm_isdst = -1;
    int64_t start = mktime(&dt) * 1000LL;
    Ledger l;
    l.start(L":memory:", start);
    assert(l.ok);
    f.time = start;
    Frame b = f;
    b.time += 2000;
    b.seconds = 2;
    l.integrate(f, b, c);
    checkClose(l.month.seconds, 1);
    checkClose(l.today.seconds, 1);
    checkClose(l.session.seconds, 2);
    Frame x = b;
    x.time += 2000;
    c.price = 10000;
    l.integrate(b, x, c);
    l.save();
    assert(l.ok);
    Summary day, month;
    l.db.totals(20261231, day, month);
    checkClose(day.wallWh, 50. / 3600);
    checkClose(month.seconds, 1);
    l.db.totals(20270101, day, month);
    checkClose(day.seconds, 3);
    checkClose(month.cost, 50. / 3600000 * (.7 + 2));
    b = x;
    x.time += 2000;
    l.integrate(b, x, c);
    l.save();
    l.db.totals(20270101, day, month);
    checkClose(day.seconds, 5);
    checkClose(month.cost, 50. / 3600000 * (.7 + 4));
    Reading desktop;
    desktop.ac = 1;
    desktop.hasBattery = 0;
    desktop.cpu = 25;
    desktop.gpuMode = 5;
    Frame ac = model(desktop, c, 30000);
    checkClose(ac.load, 37);
    checkClose(ac.wall, 37 / .9);
    checkClose(contribution(ac, ac, 2, c).wallSecs, 2);
    desktop.gpuMode = 0;
    assert(!isfinite(model(desktop, c, 31000).load));
    c.wall = 1;
    assert(!isfinite(parseWall("100 123", 10000)));
    assert(!isfinite(parseWall("9900 -1", 10000)));
    assert(!isfinite(parseWall("9900 nan", 10000)));
    assert(!isfinite(parseWall("9900 12x", 10000)));
    checkClose(parseWall("9990 123.4\r\n", 10000), 123.4);
    auto ext = model(desktop, c, 33000, 50);
    checkClose(ext.wall, 50);
    checkClose(ext.load, 45);
    assert(ext.wallMode == 1);
    checkClose(contribution(ext, ext, 2, c).wallWh, 100.0 / 3600);
    assert(!isfinite(model(desktop, c, 33000, NAN).wall));
    ext.time = b.time + 4000;
    ext.seconds = 2;
    Frame prev = ext;
    prev.time -= 2000;
    l.integrate(prev, ext, c);
    l.save();
    assert(l.ok);
    l.db.totals(20270101, day, month);
    checkClose(day.seconds, 7);
    assert(l.db.alert(202701, 80));
    assert(!l.db.alert(202701, 80));
    printf("PASS no battery, iGPU only, missing GPU, local meter freshness, external accounting and alert "
           "deduplication.\n");
    printf("PASS SQLite upsert, year split, segmented pricing and history. Frame %zu shared %zu\n",
           sizeof(Frame), sizeof(Shared));
}
