#pragma once
#include "sensors.h"
#include <winsqlite/winsqlite3.h>
#include <map>
#include <ctime>
#include <limits>
#include <utility>
#include <shlobj.h>
#include <filesystem>

namespace ps
{
constexpr int Ring = 4096;
constexpr int Protocol = 20261221;
struct Config
{
    int price = -1, base = 1200, eff = 90, interval = 2, charge = 90, tray = 1;
    int budget = 0, lhm = 0, wall = 0, notifications = 1;
    static Config load(const wstring &file)
    {
        Config c;
        FILE *f = nullptr;
        if (_wfopen_s(&f, file.c_str(), L"rb") || !f)
            return c;
        char line[256];
        char key[40];
        int v;
        while (fgets(line, sizeof line, f))
        {
            if (sscanf_s(line, "%39[a-zA-Z]=%d", key, (unsigned)sizeof(key), &v) != 2)
                continue;
            auto read = [&](const char *name, int &field, int lo, int hi) {
                if (!strcmp(key, name) && v >= lo && v <= hi)
                    field = v;
            };
            read("price", c.price, -1, 999999);
            read("budget", c.budget, 0, 99999999);
            read("lhm", c.lhm, 0, 1);
            read("wall", c.wall, 0, 1);
            read("notifications", c.notifications, 0, 1);
            read("base", c.base, 0, 8000);
            read("eff", c.eff, 50, 100);
            read("charge", c.charge, 50, 100);
            read("tray", c.tray, 0, 1);
            if (v == 1 || v == 2 || v == 5 || v == 10)
                read("interval", c.interval, 1, 10);
        }
        fclose(f);
        return c;
    }
};
struct Frame
{
    int64_t time = 0;
    double cpu = NAN, cores = NAN, igpu = NAN, gpu = NAN, battery = NAN, voltage = NAN, capacity = NAN,
           full = NAN;
    double other = NAN, load = NAN, adapter = NAN, wall = NAN, seconds = 0;
    int ac = -1, percent = -1, gpuMode = 0,
        kind = 0; // 1 component estimate, 2 battery sensor, 3 battery estimate, 4 AC load only
    int cpuMode = 0, hasBattery = -1, wallMode = 0, reserved = 0;
};
static_assert(sizeof(Frame) == 144);
inline Frame model(const Reading &a, const Config &c, int64_t time, double external = NAN)
{
    Frame f{time, a.cpu, a.cores, a.igpu, a.gpu, a.battery, a.voltage, a.capacity, a.full};
    f.ac = a.ac;
    f.percent = a.percent;
    f.gpuMode = a.gpuMode;
    f.cpuMode = a.cpuMode;
    f.hasBattery = a.hasBattery;
    // The package already includes cores, integrated graphics and uncore.
    double chips = a.cpu + ((a.gpuMode == 3 || a.gpuMode == 5) ? 0 : a.gpu);
    double base = c.base * .01;
    double b = a.hasBattery == 0 ? 0 : a.battery;
    if (c.wall && a.ac == 1)
    {
        f.wallMode = -1;
        if (isfinite(external) && external > 0)
        {
            f.wallMode = 1;
            f.wall = external;
            f.adapter = external * c.eff * .01;
            double actual = f.adapter - (b > 0 ? b * 100.0 / c.charge : b);
            if (actual > 0)
            {
                f.load = actual;
                f.kind = 5;
                if (isfinite(chips) && actual >= chips)
                    f.other = actual - chips;
            }
            return f;
        }
    }
    if (a.ac == 0)
    {
        f.wall = f.adapter = 0;
        if (a.battery < 0)
        {
            f.load = -a.battery;
            f.kind = 2;
            if (isfinite(chips) && f.load >= chips)
                f.other = f.load - chips;
        }
        else if (isfinite(chips))
        {
            f.load = chips + base;
            f.other = base;
            f.kind = 3;
        }
    }
    else if (a.ac == 1 && isfinite(chips))
    {
        f.load = chips + base;
        f.other = base;
        f.kind = 4;
        if (isfinite(b) && !c.wall)
        {
            double dc = f.load + (b > 0 ? b * 100.0 / c.charge : b);
            if (dc >= 0)
            {
                f.adapter = dc;
                f.wall = dc * 100.0 / c.eff;
                f.kind = 1;
            }
        }
    }
    return f;
}
struct Summary
{
    double seconds = 0, loadSecs = 0, wallSecs = 0, batSecs = 0, loadWh = 0, wallWh = 0, batteryWh = 0,
           cost = 0;
    double cpuWh = 0, gpuWh = 0, peak = 0, wallPeak = 0, chargeWh = 0, cpuSecs = 0, gpuSecs = 0, acSecs = 0;
    void add(const Summary &x)
    {
        seconds += x.seconds;
        loadSecs += x.loadSecs;
        wallSecs += x.wallSecs;
        batSecs += x.batSecs;
        loadWh += x.loadWh;
        wallWh += x.wallWh;
        batteryWh += x.batteryWh;
        cost += x.cost;
        cpuWh += x.cpuWh;
        gpuWh += x.gpuWh;
        peak = std::max(peak, x.peak);
        wallPeak = std::max(wallPeak, x.wallPeak);
        chargeWh += x.chargeWh;
        cpuSecs += x.cpuSecs;
        gpuSecs += x.gpuSecs;
        acSecs += x.acSecs;
    }
};
static_assert(sizeof(Summary) == 128);
inline double avg(double x, double y)
{
    return isfinite(y) ? (x + y) / 2 : x;
}
inline Summary contribution(const Frame &p, const Frame &f, double seconds, const Config &c)
{
    Summary t;
    if (!(seconds > 0 && seconds <= 35) || !p.time || !f.time)
        return t;
    t.seconds = seconds;
    // CPU is a delta over this interval, GPU is a rolling sensor power.
    double gpu = avg(f.gpu, p.gpu);
    if (isfinite(f.cpu))
    {
        t.cpuSecs = seconds;
        t.cpuWh = f.cpu * seconds / 3600;
    }
    if (isfinite(gpu))
    {
        t.gpuSecs = seconds;
        t.gpuWh = gpu * seconds / 3600;
    }
    if (p.ac != f.ac || f.ac < 0)
        return t;
    if (f.ac == 1)
        t.acSecs = seconds;
    double load = (f.kind == 2 || f.kind == 5) ? avg(f.load, p.kind == f.kind ? p.load : NAN) : f.load;
    if (f.kind != 2 && f.kind != 5 && isfinite(gpu) && isfinite(f.gpu))
        load += gpu - f.gpu;
    if (isfinite(load))
    {
        t.loadSecs = seconds;
        t.loadWh = load * seconds / 3600;
        t.peak = f.load;
    }
    if (f.ac == 0)
    {
        t.wallSecs = seconds;
        if (f.kind == 2)
        {
            t.batSecs = seconds;
            t.batteryWh = t.loadWh;
        }
    }
    else if (f.wallMode == 1 && p.wallMode == 1 && isfinite(f.wall) && isfinite(p.wall))
    {
        t.wallSecs = seconds;
        t.wallWh = avg(f.wall, p.wall) * seconds / 3600;
        t.wallPeak = f.wall;
        t.cost = t.wallWh * std::max(0, c.price) / 1e7;
        if (f.battery > 0)
            t.chargeWh = f.battery * seconds / 3600;
    }
    else if (f.wallMode == 0 && isfinite(f.wall))
    {
        double b = f.hasBattery == 0 ? 0 : avg(f.battery, p.battery);
        double wall = (load + (b > 0 ? b * 100.0 / c.charge : b)) * 100.0 / c.eff;
        if (wall >= 0)
        {
            t.wallSecs = seconds;
            t.wallWh = wall * seconds / 3600;
            t.wallPeak = f.wall;
            t.cost = t.wallWh * std::max(0, c.price) / 1e7;
            t.chargeWh = std::max(0., b) * seconds / 3600;
        }
    }
    return t;
}
struct Bucket
{
    int key = 0, slot = 0, rate = 0, base = 0, eff = 0, charge = 0;
    Summary data{};
    int external = 0, pad = 0;
};
struct Shared
{
    LONG seq = 0;
    int version = Protocol, index = 0, count = 0, day = 0, dbOK = 0, interval = 0, pid = 0;
    Summary today{}, month{}, session{};
    Bucket pending{};
    Config config{};
    int64_t started = 0;
    Frame ring[Ring]{};
    wchar_t device[128]{}, processor[128]{}, graphics[128]{}, integrated[128]{};
};
static_assert(offsetof(Shared, ring) == 624);
inline int64_t utcMs()
{
    FILETIME ft{};
    GetSystemTimePreciseAsFileTime(&ft);
    ULARGE_INTEGER u;
    u.HighPart = ft.dwHighDateTime;
    u.LowPart = ft.dwLowDateTime;
    return int64_t(u.QuadPart / 10000) - 11644473600000LL;
}
struct Local
{
    int day, slot, ms;
    explicit Local(int64_t time)
    {
        time_t sec = time / 1000;
        tm t{};
        localtime_s(&t, &sec);
        day = (t.tm_year + 1900) * 10000 + (t.tm_mon + 1) * 100 + t.tm_mday;
        slot = t.tm_hour * 12 + t.tm_min / 5;
        ms = ((t.tm_min % 5) * 60 + t.tm_sec) * 1000 + int(time % 1000);
    }
};
class Store
{
    sqlite3 *db = nullptr;
    sqlite3_stmt *insert = nullptr;
    sqlite3_stmt *measured = nullptr;
    bool exec(const char *sql)
    {
        return sqlite3_exec(db, sql, nullptr, nullptr, nullptr) == SQLITE_OK;
    }

  public:
    ~Store()
    {
        close();
    }
    void close()
    {
        if (insert)
        {
            sqlite3_finalize(insert);
            insert = nullptr;
        }
        if (measured)
        {
            sqlite3_finalize(measured);
            measured = nullptr;
        }
        if (db)
        {
            sqlite3_close_v2(db);
            db = nullptr;
        }
    }
    bool open(const wstring &filename)
    {
        close();
        if (sqlite3_open16(filename.c_str(), &db) != SQLITE_OK)
            return false;
        sqlite3_busy_timeout(db, 1500);
        if (!exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA wal_autocheckpoint=64; PRAGMA "
                  "cache_size=-512;"
                  "CREATE TABLE IF NOT EXISTS usage(day INTEGER,slot INTEGER,rate INTEGER,base INTEGER,eff "
                  "INTEGER,charge INTEGER,"
                  "seconds REAL,loadSecs REAL,wallSecs REAL,batSecs REAL,loadWh REAL,wallWh REAL,batteryWh "
                  "REAL,cost REAL,"
                  "cpuWh REAL,gpuWh REAL,peak REAL,wallPeak REAL,chargeWh REAL,cpuSecs REAL,gpuSecs "
                  "REAL,acSecs REAL,"
                  "PRIMARY KEY(day,slot,rate,base,eff,charge)) WITHOUT ROWID;"))
            return false;
        if (!exec("CREATE TABLE IF NOT EXISTS external_input AS SELECT * FROM usage WHERE 0;"
                  "CREATE UNIQUE INDEX IF NOT EXISTS external_index ON "
                  "external_input(day,slot,rate,base,eff,charge);"
                  "CREATE VIEW IF NOT EXISTS power_history AS SELECT *,0 AS external FROM usage UNION ALL "
                  "SELECT *,1 AS external FROM external_input;"
                  "CREATE TABLE IF NOT EXISTS events(stamp INTEGER PRIMARY KEY,kind INTEGER,watts REAL);"
                  "CREATE TABLE IF NOT EXISTS alerts(month INTEGER,level INTEGER,PRIMARY KEY(month,level));"))
            return false;
        std::string sql =
            "INSERT INTO usage VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?) ON CONFLICT DO UPDATE SET "
            "seconds=seconds+excluded.seconds,loadSecs=loadSecs+excluded.loadSecs,wallSecs=wallSecs+excluded."
            "wallSecs,"
            "batSecs=batSecs+excluded.batSecs,loadWh=loadWh+excluded.loadWh,wallWh=wallWh+excluded.wallWh,"
            "batteryWh=batteryWh+excluded.batteryWh,cost=cost+excluded.cost,cpuWh=cpuWh+excluded.cpuWh,gpuWh="
            "gpuWh+excluded.gpuWh,"
            "peak=max(peak,excluded.peak),wallPeak=max(wallPeak,excluded.wallPeak),chargeWh=chargeWh+"
            "excluded.chargeWh,"
            "cpuSecs=cpuSecs+excluded.cpuSecs,gpuSecs=gpuSecs+excluded.gpuSecs,acSecs=acSecs+excluded.acSecs";
        if (sqlite3_prepare_v2(db, sql.c_str(), -1, &insert, nullptr) != SQLITE_OK)
            return false;
        sql.replace(sql.find("usage"), 5, "external_input");
        return sqlite3_prepare_v2(db, sql.c_str(), -1, &measured, nullptr) == SQLITE_OK;
    }
    void event(int64_t stamp, int kind, double watts)
    {
        if (!db)
            return;
        sqlite3_stmt *st = nullptr;
        if (sqlite3_prepare_v2(db, "INSERT OR IGNORE INTO events VALUES(?,?,?)", -1, &st, nullptr) ==
            SQLITE_OK)
        {
            sqlite3_bind_int64(st, 1, stamp);
            sqlite3_bind_int(st, 2, kind);
            if (isfinite(watts))
                sqlite3_bind_double(st, 3, watts);
            sqlite3_step(st);
        }
        sqlite3_finalize(st);
    }
    bool alert(int month, int threshold)
    {
        if (!db)
            return false;
        auto sql = std::string("INSERT OR IGNORE INTO alerts VALUES(") + std::to_string(month) + "," +
                   std::to_string(threshold) + ")";
        return exec(sql.c_str()) && sqlite3_changes(db) > 0;
    }
    bool write(const Bucket &b)
    {
        auto stmt = b.external ? measured : insert;
        if (!stmt)
            return false;
        int i = 0;
        for (int v : {b.key, b.slot, b.rate, b.base, b.eff, b.charge})
            sqlite3_bind_int(stmt, ++i, v);
        const auto &t = b.data;
        for (double v :
             {t.seconds, t.loadSecs, t.wallSecs, t.batSecs, t.loadWh, t.wallWh, t.batteryWh, t.cost, t.cpuWh,
              t.gpuWh, t.peak, t.wallPeak, t.chargeWh, t.cpuSecs, t.gpuSecs, t.acSecs})
            sqlite3_bind_double(stmt, ++i, v);
        bool ok = sqlite3_step(stmt) == SQLITE_DONE;
        sqlite3_reset(stmt);
        return ok;
    }
    bool totals(int day, Summary &today, Summary &month)
    {
        if (!insert)
            return false;
        sqlite3_stmt *q = nullptr;
        if (sqlite3_prepare_v2(
                db,
                "SELECT "
                "day,sum(seconds),sum(loadSecs),sum(wallSecs),sum(batSecs),sum(loadWh),sum(wallWh),sum("
                "batteryWh),sum(cost),sum(cpuWh),sum(gpuWh),max(peak),max(wallPeak),sum(chargeWh),sum("
                "cpuSecs),sum(gpuSecs),sum(acSecs) FROM power_history WHERE day BETWEEN ? AND ? GROUP BY day",
                -1, &q, nullptr) != SQLITE_OK)
            return false;
        sqlite3_bind_int(q, 1, (day / 100) * 100 + 1);
        sqlite3_bind_int(q, 2, day);
        int code;
        Summary d{}, m{};
        while ((code = sqlite3_step(q)) == SQLITE_ROW)
        {
            auto v = [&](int i) { return sqlite3_column_double(q, i); };
            Summary t{v(1), v(2),  v(3),  v(4),  v(5),  v(6),  v(7),  v(8),
                      v(9), v(10), v(11), v(12), v(13), v(14), v(15), v(16)};
            if (sqlite3_column_int(q, 0) == day)
                d = t;
            m.add(t);
        }
        sqlite3_finalize(q);
        if (code != SQLITE_DONE)
            return false;
        today = d;
        month = m;
        return true;
    }
};
struct Ledger
{
    Store db;
    wstring path;
    Summary today{}, month{}, session{};
    Bucket pending{};
    vector<Bucket> backlog;
    bool ok = false, connected = false;
    int day = 0;
    double lastSave = 0;
    void start(wstring file, int64_t time)
    {
        path = std::move(file);
        day = Local(time).day;
        connected = db.open(path);
        ok = connected && db.totals(day, today, month);
        lastSave = mono();
    }
    void save()
    {
        lastSave = mono();
        if (pending.data.seconds > 0)
        {
            backlog.push_back(pending);
            pending = {};
        }
        if (!connected)
            connected = db.open(path);
        if (!connected)
        {
            ok = false;
            return;
        }
        while (!backlog.empty())
        {
            if (!db.write(backlog.front()))
            {
                ok = false;
                connected = false;
                return;
            }
            backlog.erase(backlog.begin());
        }
        if (!ok)
            ok = db.totals(day, today, month);
    }
    void switchDay(int key)
    {
        if (day == key)
            return;
        save();
        day = key;
        today = {};
        month = {};
        ok = connected && db.totals(day, today, month);
        for (auto &b : backlog)
        {
            if (b.key == day)
                today.add(b.data);
            if (b.key / 100 == day / 100)
                month.add(b.data);
        }
    }
    void integrate(const Frame &p, const Frame &f, const Config &c)
    {
        if (f.seconds > 0 && p.time && f.time > p.time)
        {
            auto when = p.time;
            while (when < f.time)
            {
                Local local(when);
                switchDay(local.day);
                auto end = std::min(f.time, when + 300000 - local.ms);
                double dt = f.seconds * double(end - when) / double(f.time - p.time);
                Summary d = contribution(p, f, dt, c);
                if (pending.data.seconds > 0 &&
                    (pending.slot != local.slot || pending.key != local.day || pending.rate != c.price ||
                     pending.base != c.base || pending.eff != c.eff || pending.charge != c.charge ||
                     pending.external != int(f.wallMode != 0)))
                    save();
                if (pending.data.seconds == 0)
                    pending = Bucket{local.day, local.slot, c.price, c.base, c.eff, c.charge};
                pending.external = f.wallMode != 0 ? 1 : 0;
                pending.data.add(d);
                session.add(d);
                today.add(d);
                month.add(d);
                when = end;
            }
        }
        switchDay(Local(f.time).day);
        if (mono() - lastSave >= 60)
            save();
    }
};
inline double validInterval(double dt, int64_t prev, int64_t now, int interval)
{
    if (!prev || dt < .3 || dt > interval * 2.0 + 2 || now <= prev ||
        std::abs(double(now - prev) * .001 - dt) > 1.5)
        return 0;
    return dt;
}
} // namespace ps
