using System.Buffers.Binary;
using System.Text;

namespace EdgeHud.Core;

// The strip format. See docs/protocol.md; the addon's Protocol.lua is the other half.
public static class Protocol
{
    public const int Columns = 132, Rows = 3, CellPixels = 3;
    public const int StripWidth = Columns * CellPixels, StripHeight = Rows * CellPixels;
    public const int MarginLeft = 24;

    public const int ReferenceCells = 8;
    public const int FrameBytes = (Columns * Rows - ReferenceCells) * 3 / 8;
    public const int HeaderBytes = 7, CrcBytes = 2;
    public const int MaxPayload = FrameBytes - HeaderBytes - CrcBytes;
    public const int MaxPages = 32, MaxTextBytes = 48, MaxObjectiveBytes = 80, MaxLineBytes = 160, MaxQuests = 60;

    public const byte Version = 1;
    public const byte CharacterMessage = 1, StatusMessage = 2, QuestMessage = 3, QuestListMessage = 4, TrainerMessage = 5, ProfessionsMessage = 6, MaterialsMessage = 7, RecipesMessage = 8, RunMessage = 9, KillsMessage = 10, StepMessage = 11, CooldownsMessage = 12, WindowMessage = 13;

    // Black, white, red, green, blue, cyan, magenta, yellow. Bit 2 is red, bit 0 is blue.
    public static ReadOnlySpan<byte> References => [0b000, 0b111, 0b100, 0b010, 0b001, 0b011, 0b101, 0b110];

    // CRC-16/CCITT-FALSE
    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc;
    }

    public static byte[] EncodeFrame(Frame frame)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Payload.Length, MaxPayload);
        var bytes = new byte[FrameBytes];
        bytes[0] = Version;
        bytes[1] = frame.Sequence;
        bytes[2] = frame.Type;
        bytes[3] = frame.MessageId;
        bytes[4] = frame.Page;
        bytes[5] = frame.PageCount;
        bytes[6] = (byte)frame.Payload.Length;
        frame.Payload.CopyTo(bytes, HeaderBytes);
        var end = HeaderBytes + frame.Payload.Length;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(end), Crc16(bytes.AsSpan(0, end)));
        return bytes;
    }

    public static Reject DecodeFrame(ReadOnlySpan<byte> bytes, out Frame? frame)
    {
        frame = null;
        if (bytes.Length < FrameBytes) return Reject.BadLength;
        if (bytes[0] != Version) return Reject.WrongVersion;
        int length = bytes[6];
        if (length > MaxPayload) return Reject.BadLength;
        var end = HeaderBytes + length;
        if (BinaryPrimitives.ReadUInt16BigEndian(bytes[end..]) != Crc16(bytes[..end])) return Reject.BadChecksum;
        if (bytes[5] is 0 or > MaxPages || bytes[4] >= bytes[5]) return Reject.BadLength;
        frame = new Frame(bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes.Slice(HeaderBytes, length).ToArray());
        return Reject.None;
    }

    // Splits a payload into frames, one per page
    public static IReadOnlyList<Frame> Paginate(byte[] payload, byte type, byte messageId, byte firstSequence)
    {
        var pages = Math.Max(1, (payload.Length + MaxPayload - 1) / MaxPayload);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pages, MaxPages);
        return [.. payload.Length == 0
            ? [new Frame(firstSequence, type, messageId, 0, 1, [])]
            : payload.Chunk(MaxPayload).Select((chunk, i) =>
                new Frame((byte)(firstSequence + i), type, messageId, (byte)i, (byte)pages, chunk))];
    }

    // Builds a field list. A null value is left out, which reads back as null.
    private sealed class FieldWriter
    {
        private readonly List<byte> _bytes = [];

        public byte[] Bytes => [.. _bytes];

        public static byte[] Cut(string text, int limit)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length <= limit) return bytes;
            var n = limit;
            while (n > 0 && (bytes[n] & 0xC0) == 0x80) n--;
            return bytes[..n];
        }

        public void Raw(byte id, byte[] value) => _bytes.AddRange([id, (byte)value.Length, .. value]);

        public void Text(byte id, string? value)
        {
            if (value is not null) Raw(id, Cut(value, MaxTextBytes));
        }

        public void U8(byte id, int? value)
        {
            if (value is { } v) Raw(id, [(byte)Math.Clamp(v, 0, 255)]);
        }

        public void U32(byte id, long? value)
        {
            if (value is { } v) Raw(id, BigEndian((uint)Math.Clamp(v, 0, uint.MaxValue)));
        }

        public static byte[] BigEndian(uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            return bytes;
        }
    }

    // Null when the field list itself is malformed
    private static List<(byte Id, byte[] Value)>? ReadFields(ReadOnlySpan<byte> payload)
    {
        var fields = new List<(byte, byte[])>();
        while (payload.Length > 0)
        {
            if (payload.Length < 2 || payload.Length < 2 + payload[1]) return null;
            fields.Add((payload[0], payload.Slice(2, payload[1]).ToArray()));
            payload = payload[(2 + payload[1])..];
        }
        return fields;
    }

    private static string Text(byte[] value) => Encoding.UTF8.GetString(value);
    private static uint U32(byte[] value) => BinaryPrimitives.ReadUInt32BigEndian(value);

    public static byte[] EncodeCharacter(CharacterSnapshot s)
    {
        var w = new FieldWriter();
        w.Text(1, s.Name);
        w.Text(2, s.Realm);
        w.Text(3, s.Class);
        w.U8(4, s.Level);
        w.U32(5, s.Xp);
        w.U32(6, s.XpMax);
        w.U32(7, s.Rested);
        w.Text(8, s.Zone);
        w.Text(9, s.Subzone);
        w.U8(10, s.LevelCap);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static CharacterSnapshot? DecodeCharacter(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        var s = new CharacterSnapshot();
        foreach (var (id, value) in fields)
            s = id switch
            {
                1 => s with { Name = Text(value) },
                2 => s with { Realm = Text(value) },
                3 => s with { Class = Text(value) },
                4 when value.Length == 1 => s with { Level = value[0] },
                5 when value.Length == 4 => s with { Xp = U32(value) },
                6 when value.Length == 4 => s with { XpMax = U32(value) },
                7 when value.Length == 4 => s with { Rested = U32(value) },
                8 => s with { Zone = Text(value) },
                9 => s with { Subzone = Text(value) },
                10 when value.Length == 1 => s with { LevelCap = value[0] },
                _ => s,
            };
        return s;
    }

    public static byte[] EncodeStatus(StatusSnapshot s)
    {
        var w = new FieldWriter();
        w.Text(1, s.Owner);
        w.U32(2, s.Money);
        w.U8(3, s.FreeSlots);
        w.U8(4, s.TotalSlots);
        w.U8(5, s.LowestDurability);
        w.U8(6, s.BrokenItems);
        w.U8(7, s.TalentPoints);
        if (s.TrainerVisited is null) w.U8(8, null);
        else w.U8(8, s.TrainerVisited.Value ? 1 : 0);
        w.U8(9, s.TrainerReady);
        w.U8(10, s.TrainerNextLevel);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static StatusSnapshot? DecodeStatus(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        var s = new StatusSnapshot();
        foreach (var (id, value) in fields)
            s = id switch
            {
                1 => s with { Owner = Text(value) },
                2 when value.Length == 4 => s with { Money = U32(value) },
                3 when value.Length == 1 => s with { FreeSlots = value[0] },
                4 when value.Length == 1 => s with { TotalSlots = value[0] },
                5 when value.Length == 1 => s with { LowestDurability = value[0] },
                6 when value.Length == 1 => s with { BrokenItems = value[0] },
                7 when value.Length == 1 => s with { TalentPoints = value[0] },
                8 when value.Length == 1 => s with { TrainerVisited = value[0] != 0 },
                9 when value.Length == 1 => s with { TrainerReady = value[0] },
                10 when value.Length == 1 => s with { TrainerNextLevel = value[0] },
                _ => s,
            };
        return s;
    }

    public static byte[] EncodeQuest(QuestSnapshot q)
    {
        var w = new FieldWriter();
        w.U32(1, q.Id);
        w.Text(2, q.Title);
        w.U8(3, q.Level);
        w.U8(4, (q.Ready ? 1 : 0) | (q.Failed ? 2 : 0));
        w.U32(6, q.Xp);
        foreach (var o in q.Objectives)
        {
            var value = new byte[5];
            BinaryPrimitives.WriteUInt16BigEndian(value, (ushort)Math.Clamp(o.Done, 0, ushort.MaxValue));
            BinaryPrimitives.WriteUInt16BigEndian(value.AsSpan(2), (ushort)Math.Clamp(o.Needed, 0, ushort.MaxValue));
            value[4] = (byte)(o.Finished ? 1 : 0);
            w.Raw(5, [.. value, .. FieldWriter.Cut(o.Text, MaxObjectiveBytes)]);
        }
        return w.Bytes;
    }

    // Null when the field list is malformed or has no quest id
    public static QuestSnapshot? DecodeQuest(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        var q = new QuestSnapshot();
        var objectives = new List<QuestObjective>();
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1 when value.Length == 4: q = q with { Id = U32(value) }; break;
                case 2: q = q with { Title = Text(value) }; break;
                case 3 when value.Length == 1: q = q with { Level = value[0] }; break;
                case 4 when value.Length == 1: q = q with { Ready = (value[0] & 1) != 0, Failed = (value[0] & 2) != 0 }; break;
                case 6 when value.Length == 4: q = q with { Xp = U32(value) }; break;
                case 5 when value.Length >= 5:
                    objectives.Add(new QuestObjective(Text(value[5..]), BinaryPrimitives.ReadUInt16BigEndian(value),
                        BinaryPrimitives.ReadUInt16BigEndian(value.AsSpan(2)), value[4] != 0));
                    break;
            }
        return q.Id == 0 ? null : q with { Objectives = objectives };
    }

    public static byte[] EncodeTrainer(TrainerSnapshot trainer)
    {
        var w = new FieldWriter();
        w.Text(1, trainer.Owner);
        foreach (var s in trainer.Spells) w.Raw(2, [(byte)s.Level, (byte)(s.Rank ?? 0), .. FieldWriter.Cut(s.Name, MaxTextBytes)]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static TrainerSnapshot? DecodeTrainer(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null;
        var spells = new List<TrainerSpell>();
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2 when value.Length > 2: spells.Add(new TrainerSpell(Text(value[2..]), value[1] == 0 ? null : value[1], value[0])); break;
            }
        return new TrainerSnapshot(owner, spells);
    }

    public static byte[] EncodeProfessions(ProfessionsSnapshot professions)
    {
        var w = new FieldWriter();
        w.Text(1, professions.Owner);
        if (professions.Known is not { } known) return w.Bytes;
        w.U8(2, known.Count);
        foreach (var p in known)
            w.Raw(3, [(byte)(p.Id >> 8), (byte)p.Id, (byte)(p.Skill >> 8), (byte)p.Skill, (byte)(p.Maximum >> 8), (byte)p.Maximum, .. FieldWriter.Cut(p.Name, MaxTextBytes)]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static ProfessionsSnapshot? DecodeProfessions(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null;
        List<Profession>? known = null;
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2: known = []; break;
                case 3 when value.Length > 6: known?.Add(new Profession(value[0] << 8 | value[1], Text(value[6..]), value[2] << 8 | value[3], value[4] << 8 | value[5])); break;
            }
        return new ProfessionsSnapshot(owner, known);
    }

    public static byte[] EncodeMaterials(MaterialsSnapshot materials)
    {
        var w = new FieldWriter();
        w.Text(1, materials.Owner);
        if (materials.Known is not { } known) return w.Bytes;
        w.U8(2, known.Count);
        foreach (var m in known)
            w.Raw(3, [(byte)(m.Id >> 24), (byte)(m.Id >> 16), (byte)(m.Id >> 8), (byte)m.Id, (byte)(m.Bags >> 8), (byte)m.Bags, (byte)(m.Bank >> 8), (byte)m.Bank]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static MaterialsSnapshot? DecodeMaterials(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null;
        List<OwnedItem>? known = null;
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2: known = []; break;
                case 3 when value.Length == 8: known?.Add(new OwnedItem(U32(value[..4]), value[4] << 8 | value[5], value[6] << 8 | value[7])); break;
            }
        return new MaterialsSnapshot(owner, known);
    }

    public static byte[] EncodeRecipes(RecipesSnapshot recipes)
    {
        var w = new FieldWriter();
        w.Text(1, recipes.Owner);
        if (recipes.Side is { } side) w.U8(4, side == "Alliance" ? 1 : 2);
        if (recipes.Known is not { } known) return w.Bytes;
        w.U8(2, known.Count);
        foreach (var id in known) w.Raw(3, [(byte)(id >> 24), (byte)(id >> 16), (byte)(id >> 8), (byte)id]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static RecipesSnapshot? DecodeRecipes(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null, side = null;
        List<long>? known = null;
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2: known ??= []; break;
                case 3 when value.Length == 4: known?.Add(U32(value)); break;
                case 4 when value.Length == 1: side = value[0] switch { 1 => "Alliance", 2 => "Horde", _ => null }; break;
            }
        return new RecipesSnapshot(owner, side, known);
    }

    public static byte[] EncodeRun(RunSnapshot run)
    {
        var w = new FieldWriter();
        w.Text(1, run.Owner);
        w.U32(2, run.Instance);
        w.Text(3, run.Name);
        w.U32(4, run.Map);
        w.U32(5, run.Started);
        w.U32(6, run.Xp);
        w.U32(7, run.Money);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static RunSnapshot? DecodeRun(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        var run = new RunSnapshot();
        foreach (var (id, value) in fields)
            run = id switch
            {
                1 => run with { Owner = Text(value) },
                2 when value.Length == 4 => run with { Instance = U32(value) },
                3 => run with { Name = Text(value) },
                4 when value.Length == 4 => run with { Map = U32(value) },
                5 when value.Length == 4 => run with { Started = U32(value) },
                6 when value.Length == 4 => run with { Xp = U32(value) },
                7 when value.Length == 4 => run with { Money = U32(value) },
                _ => run,
            };
        return run;
    }

    public static byte[] EncodeKills(KillsSnapshot kills)
    {
        var w = new FieldWriter();
        w.Text(1, kills.Owner);
        w.U32(2, kills.Instance);
        w.U32(5, kills.Started);
        foreach (var (field, list) in new[] { ((byte)8, kills.Encounters), ((byte)9, kills.Names) })
            foreach (var k in list) w.Raw(field, [.. FieldWriter.BigEndian((uint)k.Id), (byte)(k.After >> 8), (byte)k.After]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static KillsSnapshot? DecodeKills(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null;
        long? instance = null, started = null;
        List<Kill> encounters = [], names = [];
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2 when value.Length == 4: instance = U32(value); break;
                case 5 when value.Length == 4: started = U32(value); break;
                case 8 or 9 when value.Length == 6: (id == 8 ? encounters : names).Add(new Kill(U32(value[..4]), value[4] << 8 | value[5])); break;
            }
        return new KillsSnapshot(owner, instance, started, encounters, names);
    }

    public static byte[] EncodeStep(StepSnapshot step)
    {
        var w = new FieldWriter();
        w.Text(1, step.Owner);
        w.Text(2, step.Guide);
        foreach (var s in step.Steps)
        {
            w.Raw(3, [(byte)(s.Index >> 8), (byte)s.Index, (byte)(s.Meanwhile ? 1 : 0), .. FieldWriter.Cut(s.Title ?? "", MaxTextBytes)]);
            foreach (var l in s.Lines) w.Raw(4, [(byte)((l.Done ? 1 : 0) | (l.Info ? 2 : 0)), .. FieldWriter.Cut(l.Text, MaxLineBytes)]);
        }
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static StepSnapshot? DecodeStep(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null, guide = null;
        var steps = new List<GuideStep>();
        List<StepLine>? lines = null;
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2: guide = Text(value); break;
                case 3 when value.Length >= 3:
                    lines = [];
                    steps.Add(new GuideStep(value[0] << 8 | value[1], value.Length > 3 ? Text(value[3..]) : null, (value[2] & 1) != 0, lines));
                    break;
                case 4 when value.Length > 1: lines?.Add(new StepLine(Text(value[1..]), (value[0] & 1) != 0, (value[0] & 2) != 0)); break;
            }
        return new StepSnapshot(owner, guide, steps);
    }

    public static byte[] EncodeCooldowns(CooldownsSnapshot cooldowns)
    {
        var w = new FieldWriter();
        w.Text(1, cooldowns.Owner);
        w.Text(2, cooldowns.Home);
        w.U32(3, cooldowns.Hearthstone);
        foreach (var c in cooldowns.Crafts ?? [])
            w.Raw(4, [.. FieldWriter.BigEndian((uint)c.Id), .. FieldWriter.BigEndian((uint)(c.Ready ?? 1)), .. FieldWriter.Cut(c.Name, MaxTextBytes)]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static CooldownsSnapshot? DecodeCooldowns(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null, home = null;
        long? hearthstone = null;
        var crafts = new List<Craft>();
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2: home = Text(value); break;
                case 3 when value.Length == 4: hearthstone = U32(value); break;
                case 4 when value.Length > 8: crafts.Add(new Craft(U32(value[..4]), Text(value[8..]), U32(value[4..8]) is var ready && ready == 1 ? null : ready)); break;
            }
        return new CooldownsSnapshot(owner, home, hearthstone, crafts);
    }

    public static byte[] EncodeWindow(WindowSnapshot window)
    {
        var w = new FieldWriter();
        w.Text(1, window.Owner);
        w.U8(2, (int)window.Kind);
        w.U32(3, window.Profession);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static WindowSnapshot? DecodeWindow(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        string? owner = null;
        var kind = OpenWindow.None;
        long? profession = null;
        foreach (var (id, value) in fields)
            switch (id)
            {
                case 1: owner = Text(value); break;
                case 2 when value.Length == 1 && value[0] <= (int)OpenWindow.Trainer: kind = (OpenWindow)value[0]; break;
                case 3 when value.Length == 4: profession = U32(value); break;
            }
        return new WindowSnapshot(owner, kind, profession);
    }

    public static byte[] EncodeQuestList(QuestListSnapshot list)
    {
        var w = new FieldWriter();
        w.Text(1, list.Owner);
        if (list.Ids is { } ids) w.Raw(2, [.. ids.Take(MaxQuests).SelectMany(id => FieldWriter.BigEndian(id))]);
        return w.Bytes;
    }

    // Null when the field list itself is malformed
    public static QuestListSnapshot? DecodeQuestList(ReadOnlySpan<byte> payload)
    {
        if (ReadFields(payload) is not { } fields) return null;
        var list = new QuestListSnapshot(null, null);
        foreach (var (id, value) in fields)
            list = id switch
            {
                1 => list with { Owner = Text(value) },
                2 when value.Length % 4 == 0 => list with { Ids = [.. value.Chunk(4).Select(U32)] },
                _ => list,
            };
        return list;
    }
}

public sealed record Frame(byte Sequence, byte Type, byte MessageId, byte Page, byte PageCount, byte[] Payload);

// What the addon sent. Null means the game did not let it read that value.
public sealed record CharacterSnapshot
{
    public string? Name { get; init; }
    public string? Realm { get; init; }
    public string? Class { get; init; }
    public int? Level { get; init; }
    public long? Xp { get; init; }
    public long? XpMax { get; init; }
    public long? Rested { get; init; }
    public string? Zone { get; init; }
    public string? Subzone { get; init; }
    public int? LevelCap { get; init; }
}

// Things to keep an eye on. Null means the game did not let the addon read it.
public sealed record StatusSnapshot
{
    // The character's name, so another character's values are never mixed in
    public string? Owner { get; init; }
    // In copper
    public long? Money { get; init; }
    public int? FreeSlots { get; init; }
    public int? TotalSlots { get; init; }
    // Percent, of the most worn item
    public int? LowestDurability { get; init; }
    public int? BrokenItems { get; init; }
    public int? TalentPoints { get; init; }
    // What the trainer teaches is only known after the addon has seen the trainer's list once
    public bool? TrainerVisited { get; init; }
    public int? TrainerReady { get; init; }
    public int? TrainerNextLevel { get; init; }
}

public sealed record QuestObjective(string Text, int Done, int Needed, bool Finished);

public sealed record QuestSnapshot
{
    public uint Id { get; init; }
    public string? Title { get; init; }
    public int? Level { get; init; }
    public bool Ready { get; init; }
    public bool Failed { get; init; }
    // What turning it in gives at the current level
    public long? Xp { get; init; }
    public IReadOnlyList<QuestObjective> Objectives { get; init; } = [];
}

// Rank: Null when the trainer didn't name one
// Level: The level it needs
public sealed record TrainerSpell(string Name, int? Rank, int Level);

// What the class trainer can teach right now
public sealed record TrainerSnapshot(string? Owner, IReadOnlyList<TrainerSpell> Spells);

// Id: The game's number for it, the same in every language
// Maximum: How far it goes until the next rank is learned
public sealed record Profession(int Id, string Name, int Skill, int Maximum);

// Known: Null when they could not be read
public sealed record ProfessionsSnapshot(string? Owner, IReadOnlyList<Profession>? Known);

// Bank: The character's bank and the account bank together
public sealed record OwnedItem(long Id, int Bags, int Bank);

// Known: The crafting materials you have. Null when they could not be counted.
public sealed record MaterialsSnapshot(string? Owner, IReadOnlyList<OwnedItem>? Known);

// Side: Alliance or Horde. Null when unknown.
// Known: Spell ids of the recipes you know. Null when they could not be read.
public sealed record RecipesSnapshot(string? Owner, string? Side, IReadOnlyList<long>? Known);

// The current dungeon run. No instance means the character isn't in a dungeon.
public sealed record RunSnapshot
{
    public string? Owner { get; init; }
    // The game's id for the dungeon, or 0 when it is hidden
    public long? Instance { get; init; }
    public string? Name { get; init; }
    public long? Map { get; init; }
    // The first pull, in seconds since 1970. Null before it.
    public long? Started { get; init; }
    public long? Xp { get; init; }
    // In copper
    public long? Money { get; init; }
}

// After: Seconds after the first pull
public sealed record Kill(long Id, int After);

// Encounters: By the game's encounter id
// Names: Everything that died, by DungeonRun.NameSum
public sealed record KillsSnapshot(string? Owner, long? Instance, long? Started, IReadOnlyList<Kill> Encounters, IReadOnlyList<Kill> Names);

// Info: Only explains something; there is nothing to finish
public sealed record StepLine(string Text, bool Done, bool Info);

// Title: Null when the step only has a number
// Meanwhile: Goes on besides the step you are on
public sealed record GuideStep(int Index, string? Title, bool Meanwhile, IReadOnlyList<StepLine> Lines);

// What the RestedXP addon shows. No steps without it or without a guide in it.
public sealed record StepSnapshot(string? Owner, string? Guide, IReadOnlyList<GuideStep> Steps);

// Ready: When it can be used again, in seconds since 1970, or 0 for now. Null while the game hides it.
public sealed record Craft(long Id, string Name, long? Ready);

// Home: where the hearthstone goes. Hearthstone: when it's ready, as in Craft. Crafts: known ones with a long cooldown
public sealed record CooldownsSnapshot(string? Owner, string? Home, long? Hearthstone, IReadOnlyList<Craft>? Crafts);

// The numbers are the ones on the strip
public enum OpenWindow { None = 0, Profession = 1, Trainer = 2 }

// The window that is open in the game. Profession: its skill line, as in Profession.Id
public sealed record WindowSnapshot(string? Owner, OpenWindow Kind, long? Profession);

// Which quests are in the log, in order. Null ids mean the log could not be read.
public sealed record QuestListSnapshot(string? Owner, IReadOnlyList<uint>? Ids);

public enum Reject { None, NoStrip, WrongVersion, BadLength, BadChecksum, BadPayload }
