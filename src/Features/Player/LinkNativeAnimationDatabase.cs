using System.Collections.Concurrent;

namespace Oracles;

// code/specialObjectAnimationsAndDamage.s: the cursor points past the current triple.
internal sealed class LinkNativeAnimationDatabase
{
	private static readonly ConcurrentDictionary<string, Lazy<LinkNativeAnimationDatabase>> Packs = new(StringComparer.Ordinal);
	internal static LinkNativeAnimationDatabase For(string root) => Packs.GetOrAdd(root,
		static pack => new Lazy<LinkNativeAnimationDatabase>(() => new(pack))).Value;

	private readonly OracleGame _game;
	private readonly byte[] _bank;
	private readonly int[] _pointers = new int[0x38];
	private readonly string[] _sources = new string[0x38];
	private readonly (int SourceOffset, string Oam, bool SelfContained)[] _graphics;

	private LinkNativeAnimationDatabase(string root)
	{
		_game = OracleAssetPack.GameFor(root);
		_bank = OracleAssetCache.ReadBytes(root + "metadata/link_native_animation.bin");
		if (_bank.Length != 0x4002 || _bank[0] != 0 || _bank[1] != 0x40)
			throw new InvalidOperationException($"{root}metadata/link_native_animation.bin: expected the native $4000 animation bank.");
		var table = GeneratedTable.Load(root + "metadata/link_native_animation.tsv",
			new("native Link animations", GeneratedTableKeySemantics.Unique,
				["mode", "pointer", "source"], ["mode"], headerRequired: true));
		foreach (var row in table.Rows)
		{
			int mode = row.HexByte(0), pointer = row.HexWord(1);
			if (mode >= _pointers.Length || pointer is < 0x4000 or > 0x7ffd)
				throw row.Invalid(0, "Link mode $00..$37 and a native frame pointer");
			_pointers[mode] = pointer;
			_sources[mode] = row.RequiredString(2);
		}
		for (int mode = 0; mode < _pointers.Length; mode++)
			if (_pointers[mode] == 0)
				throw new InvalidOperationException($"{root}metadata/link_native_animation.tsv: missing Link mode ${mode:x2}.");
		var graphics = GeneratedTable.Load(root + "metadata/link_native_graphics.tsv",
			new("native Link graphics", GeneratedTableKeySemantics.Unique,
				["index", "source-offset", "upload-tiles", "oam", "source"], ["index"], headerRequired: true));
		_graphics = new (int, string, bool)[_game == OracleGame.Ages ? 256 : 248];
		if (graphics.Rows.Count != _graphics.Length)
			throw new InvalidOperationException($"{root}metadata/link_native_graphics.tsv: incomplete native graphics table.");
		for (int index = 0; index < _graphics.Length; index++)
		{
			var row = graphics.Rows[index];
			if (row.HexByte(0) != index) throw row.Invalid(0, "native graphics order");
			int tiles = row.Decimal(2, 2, 30);
			string oam = row.RequiredString(3);
			bool selfContained = true;
			foreach (string part in oam.Split(';'))
			{
				string[] fields = part.Split(',');
				if (fields.Length != 4 || fields.Any(field => !byte.TryParse(field, out _)))
					throw row.Invalid(3, "native Y,X,tile,flags bytes");
				selfContained &= (int.Parse(fields[2]) & 0xfe) + 1 < tiles;
			}
			_graphics[index] = (row.HexWord(1), oam, selfContained);
			_ = row.RequiredString(4);
		}
	}

	internal (int SourceOffset, string Oam) Graphic(int graphic, int direction, int objectId = SpecialObjectId.Link)
	{
		if ((uint)direction >= 4) throw new ArgumentOutOfRangeException(nameof(direction));
		if (objectId is not (SpecialObjectId.Link or SpecialObjectId.LinkCutscene))
			throw new ArgumentOutOfRangeException(nameof(objectId));
		// loadLinkAndCompanionAnimationFrame_body banks the threshold table by object ID.
		// Ages $08 uses $ff (fixed), Seasons $08 uses $40; ordinary Link uses $54.
		int thresholdTable = _game == OracleGame.Ages ? 0x450c : 0x4502;
		int threshold = ReadByte(thresholdTable + objectId, "loadLinkAndCompanionAnimationFrame_body@data");
		int index = graphic < threshold ? graphic : graphic + direction;
		string source = $"data/{_game.ToString().ToLowerInvariant()}/specialObjectAnimationData.s: native Link graphic ${index:x2}";
		if ((uint)index >= _graphics.Length) throw new NotSupportedException($"{source} has no graphics pointer.");
		var frame = _graphics[index];
		// shortcut: retained-tile poses need live OBJ uploads when a consumer uses them.
		if (!frame.SelfContained) throw new NotSupportedException($"{source} requires retained OBJ tiles outside its upload.");
		return (frame.SourceOffset, frame.Oam);
	}

	internal void Set(OracleRuntimeState memory, int mode, int page = 0xd0)
	{
		RequireGame(memory);
		if ((uint)mode >= _pointers.Length)
			throw new NotSupportedException($"specialObjectSetAnimation: Link mode ${mode:x2} is outside the native $00..$37 table.");
		var frame = ReadFrame(_pointers[mode], _sources[mode]);
		memory.SetWramByte((page << 8) | 0x30, (byte)mode);
		Publish(memory, frame, page);
	}

	internal void Animate(OracleRuntimeState memory, int page = 0xd0)
	{
		RequireGame(memory);
		int address = page << 8;
		byte counter = unchecked((byte)(memory.ReadWramByte(address | 0x20) - 1));
		if (counter != 0) { memory.SetWramByte(address | 0x20, counter); return; }
		int cursor = memory.ReadWramByte(address | 0x22) | memory.ReadWramByte(address | 0x23) << 8;
		Publish(memory, ReadFrame(cursor, $"specialObjectAnimate: page${page:x2}.animPointer"), page);
	}

	internal void SetPointer(OracleRuntimeState memory, int mode, int pointer, string source)
	{
		RequireGame(memory);
		memory.SetWramByte(0xd030, checked((byte)mode));
		Publish(memory, ReadFrame(pointer, source), 0xd0);
	}

	// bank6.specialObjectSetAnimation_body indexes the selected pack's object
	// pointer table before selecting a mode; cutscene $08 is not Link $00.
	internal void SetSpecialObject(OracleRuntimeState memory, int objectId, int mode) =>
		SetPointer(memory, mode, SpecialObjectPointer(objectId, mode), "specialObjectAnimationTable");

	internal int SpecialObjectFrameIndex(OracleRuntimeState memory, int objectId, int mode, int frameCount) =>
		FrameIndexAt(memory, SpecialObjectPointer(objectId, mode), frameCount, "specialObjectAnimationTable");

	// clearLinkObject and full room reloads leave no loaded frame for Link.
	internal void Clear(OracleRuntimeState memory)
	{
		RequireGame(memory);
		memory.SetWramByte(0xd030, 0);
		Publish(memory, (0, 0, 0, 0), 0xd0);
	}

	private int SpecialObjectPointer(int objectId, int mode)
	{
		if ((uint)objectId > SpecialObjectId.Raft) throw new ArgumentOutOfRangeException(nameof(objectId));
		if ((uint)mode > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(mode));
		const int agesAnimationTable = 0x4479, seasonsAnimationTable = 0x446f;
		int table = _game == OracleGame.Ages ? agesAnimationTable : seasonsAnimationTable;
		return ReadWord(ReadWord(table + objectId * 2, "specialObjectAnimationTable") + mode * 2,
			"specialObjectAnimationTable mode");
	}

	internal int FrameIndex(OracleRuntimeState memory, int mode, int frameCount)
	{
		// JUMP/CAPE atlases follow contiguous native triples; the live cursor owns their phase.
		if ((uint)mode >= _pointers.Length) throw new ArgumentOutOfRangeException(nameof(mode));
		return FrameIndexAt(memory, _pointers[mode], frameCount, _sources[mode]);
	}

	private int FrameIndexAt(OracleRuntimeState memory, int firstFrame, int frameCount, string source)
	{
		RequireGame(memory);
		if (frameCount < 1) throw new ArgumentOutOfRangeException(nameof(frameCount));
		int cursor = memory.ReadWramByte(0xd022) | memory.ReadWramByte(0xd023) << 8;
		int offset = cursor - firstFrame - 3;
		if (offset < 0 || offset % 3 != 0 || offset / 3 >= frameCount)
			throw new NotSupportedException($"{source}: native cursor ${cursor:x4} has no represented frame.");
		return offset / 3;
	}

	private int ReadWord(int address, string source) => ReadByte(address, source) | ReadByte(address + 1, source) << 8;

	private byte ReadByte(int address, string source)
	{
		if (address is < 0x4000 or > 0x7fff)
			throw new NotSupportedException($"{source}: native Link animation read ${address:x4} leaves its ROM bank.");
		return _bank[address - 0x4000 + 2];
	}

	private (byte Counter, byte Graphics, byte Parameter, int Cursor) ReadFrame(int pointer, string source)
	{
		if (ReadByte(pointer, source) == 0xff)
			pointer += 1 + ReadByte(pointer + 1, source) - 0x100;
		return (ReadByte(pointer, source), ReadByte(pointer + 1, source), ReadByte(pointer + 2, source), pointer + 3);
	}

	private static void Publish(OracleRuntimeState memory, (byte Counter, byte Graphics, byte Parameter, int Cursor) frame, int page)
	{
		int address = page << 8;
		memory.SetWramByte(address | 0x20, frame.Counter);
		memory.SetWramByte(address | 0x21, frame.Parameter);
		memory.SetWramByte(address | 0x22, (byte)frame.Cursor);
		memory.SetWramByte(address | 0x23, (byte)(frame.Cursor >> 8));
		memory.SetWramByte(address | 0x31, frame.Graphics);
	}

	private void RequireGame(OracleRuntimeState memory)
	{
		if (memory.Game != _game)
			throw new ArgumentException($"Native Link animation pack {_game} cannot animate {memory.Game}.", nameof(memory));
	}
}
