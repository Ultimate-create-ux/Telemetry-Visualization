using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Telemetry
{
    sealed class Message
    {
        public int Id, System, Component, Length;
        public byte[] Data, Wire;
        public ushort U16(int at) { return BitConverter.ToUInt16(Data, at); }
        public short I16(int at) { return BitConverter.ToInt16(Data, at); }
        public uint U32(int at) { return BitConverter.ToUInt32(Data, at); }
        public int I32(int at) { return BitConverter.ToInt32(Data, at); }
        public ulong U64(int at) { return BitConverter.ToUInt64(Data, at); }
        public float F32(int at) { return BitConverter.ToSingle(Data, at); }
    }

    sealed class MavReader
    {
        // CRC extras and payload sizes from mavlink/c_library_v2/ardupilotmega/ardupilotmega.h.
        const string Dialect = "0:50:9:9 1:124:31:43 2:137:12:12 4:237:14:14 5:217:28:28 6:104:3:3 7:119:32:32 8:117:36:36 11:89:6:6 20:214:20:20 21:159:2:2 22:220:25:25 23:168:23:23 24:24:30:52 25:23:101:101 26:170:22:24 27:144:26:29 28:67:16:16 29:115:14:16 30:39:28:28 31:246:32:48 32:185:28:28 33:104:28:28 34:237:22:22 35:244:22:22 36:222:21:37 37:212:6:7 38:9:6:7 39:254:37:38 40:230:4:5 41:28:4:4 42:28:2:18 43:132:2:3 44:221:4:9 45:232:2:3 46:11:2:2 47:153:3:8 48:41:13:21 49:39:12:20 50:78:37:37 51:196:4:5 54:15:27:27 55:3:25:25 61:167:72:72 62:183:26:26 63:119:181:181 64:191:225:225 65:118:42:42 66:148:6:6 67:21:4:4 69:243:11:30 70:124:18:38 73:38:37:38 74:20:20:20 75:158:35:35 76:152:33:33 77:143:3:10 80:14:4:4 81:106:22:22 82:49:39:51 83:22:37:37 84:143:53:53 85:140:51:51 86:5:53:53 87:150:51:51 89:231:28:28 90:183:56:56 91:63:42:42 92:54:33:33 93:47:81:81 100:175:26:34 101:102:32:117 102:158:32:117 103:208:20:57 104:56:32:116 105:93:62:63 106:138:44:44 107:108:64:65 108:32:84:92 109:185:9:9 110:84:254:254 111:34:16:18 112:174:12:12 113:124:36:39 114:237:44:44 115:4:64:64 116:76:22:24 117:128:6:6 118:56:14:14 119:116:12:12 120:134:97:97 121:237:2:2 122:203:2:2 123:250:113:113 124:87:35:57 125:203:6:6 126:220:79:81 127:25:35:35 128:226:35:35 129:46:22:24 130:29:13:13 131:223:255:255 132:85:14:39 133:6:18:18 134:229:43:43 135:203:8:8 136:1:22:22 137:195:14:16 138:109:36:120 139:168:43:43 140:181:41:41 141:47:32:32 142:72:243:243 143:131:14:16 144:127:93:93 146:103:100:100 147:154:36:54 148:178:60:78 149:200:30:60 150:134:42:42 151:219:8:8 152:208:4:8 153:188:12:12 154:84:15:15 155:22:13:13 156:19:6:6 157:21:15:15 158:134:14:15 160:78:12:12 161:68:3:3 162:189:8:9 163:127:28:28 164:154:44:44 165:21:3:3 166:21:9:9 167:144:22:22 168:1:12:12 169:234:18:18 170:73:34:34 171:181:66:66 172:22:98:98 173:83:8:8 174:167:48:48 175:138:19:19 176:234:3:3 177:240:20:20 178:47:24:24 179:189:29:29 180:52:45:47 181:174:4:4 182:229:40:40 183:85:2:2 184:159:206:206 185:186:7:7 186:72:29:29 191:92:27:27 192:36:44:54 193:71:22:26 194:98:25:33 195:120:37:37 200:134:42:42 201:205:14:14 214:69:8:8 215:101:3:3 216:50:3:3 217:202:6:6 218:17:7:7 219:162:2:2 225:208:65:73 226:207:8:8 230:163:42:42 231:105:40:40 232:151:63:65 233:35:182:182 234:150:40:40 235:179:42:42 241:90:32:32 242:104:52:60 243:85:53:61 244:95:6:6 245:130:2:2 246:184:38:38 247:81:19:19 248:8:254:254 249:204:36:36 250:49:30:30 251:170:18:18 252:44:18:18 253:83:51:54 254:46:9:9 256:71:42:42 257:131:9:9 258:187:32:232 259:92:235:237 260:146:5:14 261:179:27:61 262:12:18:23 263:133:255:255 264:49:28:32 265:26:16:20 266:193:255:255 267:35:255:255 268:14:4:4 269:109:213:217 270:59:19:22 271:22:52:54 275:126:31:32 276:18:49:50 277:62:30:30 280:70:33:33 281:48:13:13 282:123:35:35 283:74:144:149 284:99:32:32 285:137:40:49 286:210:53:57 287:1:23:23 288:20:23:23 290:251:46:46 291:10:57:57 295:234:12:12 296:158:41:41 299:19:96:98 300:217:22:22 301:243:58:58 310:28:17:17 311:95:116:116 320:243:20:20 321:88:2:2 322:243:149:149 323:78:147:147 324:132:146:146 330:23:158:167 331:91:230:233 332:236:239:239 333:231:109:109 334:72:10:53 335:225:24:24 336:245:84:84 339:199:5:5 340:99:70:70 345:209:21:21 350:232:20:252 360:11:25:25 361:93:33:33 370:75:87:109 371:10:26:26 372:26:140:140 373:117:42:42 375:251:140:140 376:199:8:8 380:232:20:20 385:147:133:133 386:132:16:16 387:4:72:72 388:8:37:37 390:156:238:240 395:0:212:212 396:50:160:160 397:182:108:108 400:110:254:254 401:183:6:6 410:160:53:53 411:106:3:3 412:33:6:6 413:77:7:7 420:20:9:73 435:134:46:47 436:193:9:9 437:30:1:1 440:66:35:35 9000:113:137:137 9005:117:34:34 10001:209:20:20 10002:186:41:41 10003:4:1:1 10004:133:9:9 10005:103:9:9 10006:193:4:4 10007:71:17:17 10008:240:14:14 10151:195:85:85 11000:134:51:52 11001:15:135:136 11002:234:179:180 11003:64:5:5 11004:11:232:232 11005:93:230:230 11010:46:49:49 11011:106:44:44 11020:205:16:16 11030:144:44:44 11031:133:44:44 11032:85:44:44 11033:195:37:37 11034:79:5:5 11035:128:8:8 11036:177:34:34 11037:130:28:28 11038:47:38:38 11039:142:9:9 11040:132:44:44 11041:208:44:44 11042:201:44:44 11043:193:44:44 11044:189:44:44 11060:162:78:78 12900:114:44:44 12901:254:59:59 12902:140:53:53 12903:249:46:46 12904:77:54:54 12905:49:43:43 12915:94:249:249 12918:139:51:51 12919:7:18:18 12920:20:5:5 42000:227:1:1 42001:239:46:46 50001:246:32:32 50002:181:246:246 50003:62:19:19 50004:240:10:10 50005:152:6:6 52000:13:100:100 52001:239:1:1";
        static readonly Dictionary<int, int[]> Definitions = Dialect.Split(' ').Select(row =>
            row.Split(':').Select(value => int.Parse(value, CultureInfo.InvariantCulture)).ToArray())
            .ToDictionary(row => row[0]);
        readonly byte[] stream = new byte[8192];
        int used;
        public int Errors { get; private set; }
        public int Unknown { get; private set; }

        static ushort Accumulate(ushort crc, byte value)
        {
            byte x = (byte)(value ^ (crc & 255));
            x = (byte)(x ^ (x << 4));
            return (ushort)((crc >> 8) ^ (x << 8) ^ (x << 3) ^ (x >> 4));
        }

        public void Push(byte[] data, int length, Action<Message> accept)
        {
            Buffer.BlockCopy(data, 0, stream, used, length);
            used += length;
            int at = 0;
            while (at < used)
            {
                byte magic = stream[at];
                if (magic != 0xFD && magic != 0xFE) { at++; continue; }
                bool v2 = magic == 0xFD;
                int header = v2 ? 10 : 6;
                if (used - at < header) break;
                int payload = stream[at + 1];
                byte flags = v2 ? stream[at + 2] : (byte)0;
                if ((flags & ~1) != 0) { Errors++; at++; continue; }
                int total = header + payload + 2 + ((flags & 1) != 0 ? 13 : 0);
                if (used - at < total) break;
                int id = v2 ? stream[at + 7] | (stream[at + 8] << 8) | (stream[at + 9] << 16)
                    : stream[at + 5];
                int[] rule;
                if (!Definitions.TryGetValue(id, out rule)) { Unknown++; at += total; continue; }
                if ((!v2 && payload != rule[2]) || (v2 && payload == 0 && rule[2] > 0))
                { Errors++; at++; continue; }

                ushort crc = 0xFFFF;
                int check = at + header + payload;
                for (int i = at + 1; i < check; i++) crc = Accumulate(crc, stream[i]);
                crc = Accumulate(crc, (byte)rule[1]);
                if (stream[check] != (byte)crc || stream[check + 1] != (byte)(crc >> 8))
                { Errors++; at++; continue; }

                var frame = new Message {
                    Id = id, Length = payload, System = stream[at + (v2 ? 5 : 3)],
                    Component = stream[at + (v2 ? 6 : 4)],
                    Data = new byte[Math.Max(payload, rule[3])], Wire = new byte[total]
                };
                Buffer.BlockCopy(stream, at + header, frame.Data, 0, payload);
                Buffer.BlockCopy(stream, at, frame.Wire, 0, total);
                accept(frame);
                at += total;
            }
            used -= at;
            if (used != 0) Buffer.BlockCopy(stream, at, stream, 0, used);
        }

        public static byte[] Frame(int id, byte[] data, byte sequence, bool v1 = false, bool sign = false)
        {
            int header = v1 ? 6 : 10;
            int length = data.Length;
            if (!v1) while (length > 1 && data[length - 1] == 0) length--;
            var bytes = new byte[header + length + 2 + (sign ? 13 : 0)];
            bytes[0] = v1 ? (byte)0xfe : (byte)0xfd;
            bytes[1] = (byte)length;
            if (v1) { bytes[2] = sequence; bytes[3] = 1; bytes[4] = 1; bytes[5] = (byte)id; }
            else { bytes[2] = sign ? (byte)1 : (byte)0; bytes[4] = sequence; bytes[5] = 1; bytes[6] = 1; bytes[7] = (byte)id; bytes[8] = (byte)(id >> 8); }
            Buffer.BlockCopy(data, 0, bytes, header, length);
            ushort crc = 0xffff;
            for (int i = 1; i < header + length; i++) crc = Accumulate(crc, bytes[i]);
            crc = Accumulate(crc, (byte)Definitions[id][1]);
            bytes[header + length] = (byte)crc;
            bytes[header + length + 1] = (byte)(crc >> 8);
            return bytes;
        }
    }

    enum Metric
    {
        Roll, Pitch, Yaw, Ax, Ay, Az, Gx, Gy, Gz, Mx, My, Mz, RelativeAltitude, GroundSpeed,
        Climb, Voltage, Current, Remaining, Satellites, Fix, Rssi, RemoteRssi, RadioErrors,
        FrameRate, BytesRate, AttitudeRate, RawAx, RawAy, RawAz, RawGx, RawGy, RawGz, RawMx, RawMy, RawMz, Ax2, Ay2, Az2, Gx2, Gy2, Gz2, Mx2, My2, Mz2, Ax3, Ay3, Az3, Gx3, Gy3, Gz3, Mx3, My3, Mz3, Count
    }

    sealed class Meter
    {
        public readonly Metric Id;
        public string Name { get; private set; }
        public readonly string Unit, Group;
        public Meter(Metric id, string name, string unit, string group)
        { Id = id; Name = name; Unit = unit; Group = group; }
        public override string ToString() { return Name; }
        public static readonly Meter[] All = {
            new Meter(Metric.Roll,"横滚角","°","姿态"),new Meter(Metric.Pitch,"俯仰角","°","姿态"),new Meter(Metric.Yaw,"航向角","°","姿态"),
            new Meter(Metric.Ax,"X 轴加速度","m/s²","IMU"),new Meter(Metric.Ay,"Y 轴加速度","m/s²","IMU"),new Meter(Metric.Az,"Z 轴加速度","m/s²","IMU"),
            new Meter(Metric.Gx,"X 轴角速度","°/s","IMU"),new Meter(Metric.Gy,"Y 轴角速度","°/s","IMU"),new Meter(Metric.Gz,"Z 轴角速度","°/s","IMU"),
            new Meter(Metric.Mx,"X 轴磁场","µT","IMU"),new Meter(Metric.My,"Y 轴磁场","µT","IMU"),new Meter(Metric.Mz,"Z 轴磁场","µT","IMU"),
            new Meter(Metric.RelativeAltitude,"相对高度","m","飞行"),new Meter(Metric.GroundSpeed,"地速","m/s","飞行"),new Meter(Metric.Climb,"垂直速度","m/s","飞行"),
            new Meter(Metric.Voltage,"主电池电压","V","飞行"),new Meter(Metric.Current,"主电池电流","A","飞行"),new Meter(Metric.Remaining,"主电池电量","%","飞行"),
            new Meter(Metric.Satellites,"卫星数","颗","飞行"),new Meter(Metric.Fix,"GPS 定位类型","","飞行"),
            new Meter(Metric.Rssi,"本地 RSSI","原始值","链路"),new Meter(Metric.RemoteRssi,"远端 RSSI","原始值","链路"),new Meter(Metric.RadioErrors,"电台接收错误","帧","链路"),
            new Meter(Metric.FrameRate,"有效帧率","Hz","链路"),new Meter(Metric.BytesRate,"接收吞吐","kB/s","链路"),new Meter(Metric.AttitudeRate,"姿态接收频率","Hz","链路"),
            new Meter(Metric.RawAx,"X 轴原始加速度","原始值","IMU"),new Meter(Metric.RawAy,"Y 轴原始加速度","原始值","IMU"),
            new Meter(Metric.RawAz,"Z 轴原始加速度","原始值","IMU"),new Meter(Metric.RawGx,"X 轴原始角速度","原始值","IMU"),
            new Meter(Metric.RawGy,"Y 轴原始角速度","原始值","IMU"),new Meter(Metric.RawGz,"Z 轴原始角速度","原始值","IMU"),
            new Meter(Metric.RawMx,"X 轴原始磁场","原始值","IMU"),
            new Meter(Metric.RawMy,"Y 轴原始磁场","原始值","IMU"),
            new Meter(Metric.RawMz,"Z 轴原始磁场","原始值","IMU"),
            new Meter(Metric.Ax2,"IMU 2 · X 轴加速度","m/s²","IMU"),
            new Meter(Metric.Ay2,"IMU 2 · Y 轴加速度","m/s²","IMU"),
            new Meter(Metric.Az2,"IMU 2 · Z 轴加速度","m/s²","IMU"),
            new Meter(Metric.Gx2,"IMU 2 · X 轴角速度","°/s","IMU"),
            new Meter(Metric.Gy2,"IMU 2 · Y 轴角速度","°/s","IMU"),
            new Meter(Metric.Gz2,"IMU 2 · Z 轴角速度","°/s","IMU"),
            new Meter(Metric.Mx2,"IMU 2 · X 轴磁场","µT","IMU"),
            new Meter(Metric.My2,"IMU 2 · Y 轴磁场","µT","IMU"),
            new Meter(Metric.Mz2,"IMU 2 · Z 轴磁场","µT","IMU"),
            new Meter(Metric.Ax3,"IMU 3 · X 轴加速度","m/s²","IMU"),
            new Meter(Metric.Ay3,"IMU 3 · Y 轴加速度","m/s²","IMU"),
            new Meter(Metric.Az3,"IMU 3 · Z 轴加速度","m/s²","IMU"),
            new Meter(Metric.Gx3,"IMU 3 · X 轴角速度","°/s","IMU"),
            new Meter(Metric.Gy3,"IMU 3 · Y 轴角速度","°/s","IMU"),
            new Meter(Metric.Gz3,"IMU 3 · Z 轴角速度","°/s","IMU"),
            new Meter(Metric.Mx3,"IMU 3 · X 轴磁场","µT","IMU"),
            new Meter(Metric.My3,"IMU 3 · Y 轴磁场","µT","IMU"),
            new Meter(Metric.Mz3,"IMU 3 · Z 轴磁场","µT","IMU")
        };
    }

    struct Sample
    {
        public long At;
        public double Value;
        public int Segment;
        public ulong? SourceTime;
        public int Sys, Comp, MessageId, Sensor;
        public Sample(long at, double value, int segment, ulong? sourceTime, Message frame, int sensor)
        {
            At=at; Value=value; Segment=segment; SourceTime=sourceTime;
            Sys=frame == null ? 0 : frame.System; Comp=frame == null ? 0 : frame.Component;
            MessageId=frame == null ? -1 : frame.Id; Sensor=sensor;
        }
    }

    sealed class History
    {
        const int Capacity = 16384;
        Sample[] samples;
        int start, count;
        public Sample? Latest { get { return count == 0 ? (Sample?)null : Get(count - 1); } }

        Sample Get(int index) { return samples[(start + index) % Capacity]; }

        public void Clear() { start=count=0; }

        public void Add(Sample point)
        {
            if (samples == null) samples = new Sample[Capacity];
            samples[(start + count) % Capacity] = point;
            if (count < Capacity) count++; else start = (start + 1) % Capacity;
        }

        public void Copy(long from, long to, List<Sample> result, int pixels)
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Get(mid).At < from) lo = mid + 1; else hi = mid;
            }
            if (lo == count) return;
            if (pixels < 1 || count - lo < pixels * 2)
            {
                for (int i = lo; i < count && Get(i).At <= to; i++) result.Add(Get(i));
                return;
            }
            long span = Math.Max(1, to - from);
            int bucket = -1;
            Sample low = default(Sample), high = default(Sample), previous = default(Sample);
            for (int i = lo; i < count; i++)
            {
                var p = Get(i);
                if (p.At > to) break;
                int next = (int)((p.At - from) * pixels / span);
                if (next != bucket || p.Segment != previous.Segment || p.At - previous.At > 2200)
                {
                    if (bucket >= 0) AddExtremes(result, low, high);
                    bucket = next; low = high = p;
                }
                if (p.Value < low.Value) low = p;
                if (p.Value > high.Value) high = p;
                previous = p;
            }
            if (bucket >= 0) AddExtremes(result, low, high);
        }

        static void AddExtremes(List<Sample> result, Sample low, Sample high)
        {
            if (low.At > high.At) { result.Add(high); result.Add(low); }
            else { result.Add(low); if (high.At != low.At || high.Value != low.Value) result.Add(high); }
        }
    }

    sealed class LinkInfo
    {
        public string Port="", State="未连接", Mode="—";
        public long Heartbeat=-1, Attitude=-1, LastPacket=-1;
        public int Frames, Bad, Unknown, System, Component;
        public double BytesRate, FrameRate, AttitudeRate;
        public bool Open;
    }

    sealed class LinkData
    {
        const double Deg = 180.0 / Math.PI;
        readonly History[] metrics = Enumerable.Range(0, (int)Metric.Count).Select(i => new History()).ToArray();
        readonly LinkInfo info = new LinkInfo();
        readonly Queue<long> frameTimes = new Queue<long>(), attitudeTimes = new Queue<long>();
        readonly Queue<KeyValuePair<long, int>> byteTimes = new Queue<KeyValuePair<long, int>>();
        readonly Queue<AttitudeTag> tags = new Queue<AttitudeTag>();
        MavReader parser = new MavReader();
        int generation, rxBytes;
        uint? boot;
        long lastRates = -1000;
        public Action<Metric, Sample> Sampled;
        public Action<byte[]> Relaying;

        struct AttitudeTag
        {
            public long At; public uint Boot; public int System, Component;
            public float Roll, Pitch, Yaw;
        }

        public void Transition(string port, bool open, string state, bool reconnect)
        {
            lock (this)
            {
                info.Port = port;
                info.Open = open;
                info.State = state;
                if (!reconnect) return;
                generation++;
                parser = new MavReader();
                info.Frames = info.Bad = info.Unknown = 0;
                info.System = info.Component = 0;
                info.Heartbeat = info.Attitude = info.LastPacket = -1;
                info.Mode = "—";
                tags.Clear(); boot = null;
                frameTimes.Clear(); attitudeTimes.Clear(); byteTimes.Clear(); rxBytes = 0;
                lastRates = -1000;
            }
        }

        public void Read(byte[] bytes, int count, long at)
        {
            lock (this)
            {
                rxBytes += count;
                byteTimes.Enqueue(new KeyValuePair<long,int>(at, count));
                parser.Push(bytes, count, frame => Decode(frame, at));
                info.Bad = parser.Errors; info.Unknown = parser.Unknown;
                UpdateRates(at);
                if (at - lastRates >= 500)
                {
                    lastRates = at;
                    Add(Metric.BytesRate, info.BytesRate, at, null, null);
                    Add(Metric.FrameRate, info.FrameRate, at, null, null);
                    Add(Metric.AttitudeRate, info.AttitudeRate, at, null, null);
                }
            }
        }

        void UpdateRates(long at)
        {
            const int period = 2000;
            while (frameTimes.Count > 0 && at - frameTimes.Peek() >= period) frameTimes.Dequeue();
            while (attitudeTimes.Count > 0 && at - attitudeTimes.Peek() >= period) attitudeTimes.Dequeue();
            while (byteTimes.Count > 0 && at - byteTimes.Peek().Key >= period) rxBytes -= byteTimes.Dequeue().Value;
            info.FrameRate = frameTimes.Count / 2.0;
            info.AttitudeRate = attitudeTimes.Count / 2.0;
            info.BytesRate = rxBytes / 2000.0;
        }

        void Decode(Message frame, long at)
        {
            info.Frames++; info.LastPacket = at; frameTimes.Enqueue(at);
            if (Relaying != null) Relaying(frame.Wire);
            if (frame.Id == 109)
            {
                if (frame.Data[4] != 255) Add(Metric.Rssi, frame.Data[4], at, null, frame);
                if (frame.Data[5] != 255) Add(Metric.RemoteRssi, frame.Data[5], at, null, frame);
                Add(Metric.RadioErrors, frame.U16(0), at, null, frame);
                return;
            }
            if (frame.Id == 0 && frame.System > 0 && frame.Data[4] != 6 && frame.Data[5] != 8)
            {
                if (info.System == 0 || at - info.Heartbeat > 3200)
                {
                    if (info.System != 0 && (info.System != frame.System || info.Component != frame.Component))
                    { generation++; boot = null; tags.Clear(); info.Attitude = -1; attitudeTimes.Clear(); }
                    info.System = frame.System; info.Component = frame.Component;
                }
                if (info.System == frame.System && info.Component == frame.Component)
                { info.Heartbeat = at; info.Mode = ModeName(frame); }
                return;
            }
            if (info.System == 0 || info.System != frame.System || info.Component != frame.Component) return;
            switch(frame.Id)
            {
                case 30:
                    uint time = frame.U32(0);
                    if (boot.HasValue && (long)boot.Value - time > 2000) { generation++; tags.Clear(); }
                    boot = time;
                    double yaw = frame.F32(12) * Deg;
                    Add(Metric.Roll, frame.F32(4) * Deg, at, time, frame);
                    Add(Metric.Pitch, frame.F32(8) * Deg, at, time, frame);
                    Add(Metric.Yaw, (yaw % 360 + 360) % 360, at, time, frame);
                    if (!float.IsNaN(frame.F32(4)) && !float.IsNaN(frame.F32(8)) && !float.IsNaN(frame.F32(12)) &&
                        !float.IsInfinity(frame.F32(4)) && !float.IsInfinity(frame.F32(8)) && !float.IsInfinity(frame.F32(12)))
                    {
                        info.Attitude = at; attitudeTimes.Enqueue(at);
                        tags.Enqueue(new AttitudeTag { At=at, Boot=time, System=frame.System, Component=frame.Component,
                            Roll=frame.F32(4), Pitch=frame.F32(8), Yaw=frame.F32(12) });
                        while (tags.Count > 60) tags.Dequeue();
                    }
                    break;
                case 26: case 116: case 129:
                    int instance=frame.Id==26?0:frame.Id==116?1:2;
                    for (int i=0; i<3; i++)
                    {
                        Add(ImuMetric(instance,0)+i,frame.I16(4+i*2)*0.00980665,at,frame.U32(0),frame,instance);
                        Add(ImuMetric(instance,1)+i,frame.I16(10+i*2)*Deg/1000,at,frame.U32(0),frame,instance);
                        Add(ImuMetric(instance,2)+i,frame.I16(16+i*2)*0.1,at,frame.U32(0),frame,instance);
                    }
                    break;
                case 27:
                    if (frame.Length > 26 && frame.Data[26] != 0) break;
                    for (int i=0; i<3; i++)
                    {
                        Add(Metric.RawAx+i,frame.I16(8+i*2),at,frame.U64(0),frame,0);
                        Add(Metric.RawGx+i,frame.I16(14+i*2),at,frame.U64(0),frame,0);
                        Add(Metric.RawMx+i,frame.I16(20+i*2),at,frame.U64(0),frame,0);
                    }
                    break;
                case 105:
                    int sensor=frame.Length>62?frame.Data[62]:0;
                    if(sensor>2)break;
                    var changed = frame.U16(60);
                    for (int i=0; i<3; i++)
                    {
                        if ((changed & (1 << i)) != 0) Add(ImuMetric(sensor,0)+i,frame.F32(8+i*4),at,frame.U64(0),frame,sensor);
                        if ((changed & (1 << (3+i))) != 0) Add(ImuMetric(sensor,1)+i,frame.F32(20+i*4)*Deg,at,frame.U64(0),frame,sensor);
                        if ((changed & (1 << (6+i))) != 0) Add(ImuMetric(sensor,2)+i,frame.F32(32+i*4)*100,at,frame.U64(0),frame,sensor);
                    }
                    break;
                case 33:
                    Add(Metric.RelativeAltitude, frame.I32(16)/1000.0, at, frame.U32(0), frame);
                    Add(Metric.GroundSpeed, Math.Sqrt((double)frame.I16(20)*frame.I16(20)+(double)frame.I16(22)*frame.I16(22))/100, at, frame.U32(0), frame);
                    Add(Metric.Climb, -frame.I16(24)/100.0, at, frame.U32(0), frame);
                    break;
                case 24:
                    Add(Metric.Fix, frame.Data[28], at, frame.U64(0), frame);
                    if (frame.Data[29] != 255) Add(Metric.Satellites, frame.Data[29], at, frame.U64(0), frame);
                    break;
                case 1:
                    if (frame.U16(14) != 65535) Add(Metric.Voltage,frame.U16(14)/1000.0,at,null,frame);
                    if (frame.I16(16) != -1) Add(Metric.Current,frame.I16(16)/100.0,at,null,frame);
                    if ((sbyte)frame.Data[30] >= 0) Add(Metric.Remaining,frame.Data[30],at,null,frame);
                    break;
                case 147:
                    if (frame.Data[32] != 0) break;
                    int mv=0;
                    for (int i=0;i<10;i++) { ushort cell=frame.U16(10+i*2); if (cell!=65535) mv+=cell; }
                    if (mv>0) Add(Metric.Voltage,mv/1000.0,at,null,frame);
                    if (frame.I16(30)!=-1) Add(Metric.Current,frame.I16(30)/100.0,at,null,frame);
                    if ((sbyte)frame.Data[35]>=0) Add(Metric.Remaining,frame.Data[35],at,null,frame);
                    break;
            }
        }

        static Metric ImuMetric(int instance,int type)
        {
            return (instance==0?Metric.Ax:instance==1?Metric.Ax2:Metric.Ax3)+type*3;
        }

        static string ModeName(Message frame)
        {
            uint custom=frame.U32(0);
            if ((frame.Data[6] & 1) == 0) return "标准 " + frame.Data[6].ToString(CultureInfo.InvariantCulture);
            if (frame.Data[5] == 3 && new[] {2,3,4,13,14,15,29,35,43}.Contains((int)frame.Data[4]))
            {
                string[] copter = {"Stabilize","Acro","Alt Hold","Auto","Guided","Loiter","RTL","Circle",null,
                    "Land",null,"Drift",null,"Sport","Flip","AutoTune","PosHold","Brake","Throw","Avoid ADS‑B",
                    "Guided No GPS","Smart RTL","FlowHold","Follow","ZigZag","System ID","AutoRotate",
                    "Auto RTL","Turtle"};
                if (custom < copter.Length && copter[custom] != null) return copter[custom];
            }
            return "自定义 " + custom.ToString(CultureInfo.InvariantCulture);
        }

        void Add(Metric metric,double value,long at,ulong? source,Message frame,int sensor=0)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            var point = new Sample(at, value, generation, source, frame, sensor);
            metrics[(int)metric].Add(point);
            if (Sampled != null) Sampled(metric, point);
        }

        public void ClearHistory()
        {lock(this) foreach(var metric in metrics)metric.Clear();}

        public void ImportSample(Metric metric,Sample point)
        {
            lock(this)
            {
                generation=point.Segment;
                metrics[(int)metric].Add(point);
            }
        }

        public LinkInfo Inspect(long at)
        {
            lock (this)
            {
                UpdateRates(at);
                string state = info.State;
                if (info.Open)
                    state = info.Heartbeat < 0 ? (info.LastPacket < 0 ? "等待数据" : "等待飞控") :
                        at-info.Heartbeat >= 3200 ? "心跳超时" : "接收中";
                return new LinkInfo { Port=info.Port, State=state, Open=info.Open, Mode=info.Mode,
                    Heartbeat=info.Heartbeat, Attitude=info.Attitude, LastPacket=info.LastPacket,
                    Frames=info.Frames, Bad=info.Bad, Unknown=info.Unknown, BytesRate=info.BytesRate,
                    FrameRate=info.FrameRate, AttitudeRate=info.AttitudeRate, System=info.System, Component=info.Component };
            }
        }

        public Sample? Latest(Metric metric)
        { lock (this) { var point=metrics[(int)metric].Latest; return point.HasValue && point.Value.Segment == generation ? point : null; } }

        public void Range(Metric metric,long from,long to,List<Sample> result,int pixels)
        { lock(this) metrics[(int)metric].Copy(from,to,result,pixels); }

        public static long? ArrivalDifference(LinkData x,LinkData lr,long now)
        {
            AttitudeTag[] a,b;
            lock(x) a=x.tags.ToArray();
            lock(lr) b=lr.tags.ToArray();
            for(int i=a.Length-1;i>=0 && now-a[i].At<2500;i--)
                for(int j=b.Length-1;j>=0 && now-b[j].At<2500;j--)
                    if(a[i].Boot!=0 && a[i].Boot==b[j].Boot && a[i].System==b[j].System && a[i].Component==b[j].Component &&
                       a[i].Roll==b[j].Roll && a[i].Pitch==b[j].Pitch && a[i].Yaw==b[j].Yaw && Math.Abs(a[i].At-b[j].At)<1500)
                        return b[j].At-a[i].At;
            return null;
        }
    }

    static class Clock
    {
        static readonly Stopwatch Runtime=Stopwatch.StartNew();
        public static long Now { get { return Runtime.ElapsedMilliseconds; } }
    }
}
