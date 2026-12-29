//! Fixed-format extraction for the Apple 24H350 InstallAssistant.pkg only.
//! No path names are read from the package. Accept exactly one known PBZX region,
//! then verify its uncompressed CPIO image in memory before any output is opened.
const std = @import("std");
fn check(data: []const u8, comptime hex: []const u8) !void {
    var digest: [32]u8 = undefined;
    std.crypto.hash.sha2.Sha256.hash(data, &digest, .{});
    if (!std.mem.eql(u8, &std.fmt.bytesToHex(digest, .lower), hex)) return error.BadDigest;
}
pub fn main() !void {
    const a = std.heap.page_allocator;
    const argv = try std.process.argsAlloc(a);
    defer std.process.argsFree(a, argv);
    if (argv.len != 3) return error.InvalidArguments;
    const f = try std.fs.openFileAbsolute(argv[1], .{});
    defer f.close();
    const size = try f.getEndPos();
    // The verified first FAT32 piece contains the complete PBZX region.
    if (size != 15653327810 and size != 4000000000) return error.BadSize;
    try f.seekTo(54948);
    const data = try a.alloc(u8, 15133480);
    defer a.free(data);
    try f.reader().readNoEof(data);
    try check(data, "3ffc0d386e2924a4359b422bb59417cf503e056c2fc29708a43942edcc6ddde3");
    const out = try a.alloc(u8, 58429952);
    defer a.free(out);
    var begin: usize = 12;
    var pos: usize = 0;
    for (0..4) |_| {
        if (begin+16 > data.len) return error.BadFrame;
        const plain = std.mem.readInt(u64, data[begin..][0..8], .big);
        const compressedSize = std.mem.readInt(u64, data[begin+8..][0..8], .big);
        begin += 16;
        if (plain > out.len-pos or compressedSize > data.len-begin) return error.BadFrame;
        var src = std.io.fixedBufferStream(data[begin..][0..compressedSize]);
        // xz needs a resizable buffer for the dictionary.
        var arena = std.heap.ArenaAllocator.init(a);
        defer arena.deinit();
        var dec = try std.compress.xz.decompress(arena.allocator(),src.reader());
        defer dec.deinit();
        try dec.reader().readNoEof(out[pos..][0..plain]);
        var tail: [4]u8 = undefined;
        if (try dec.reader().read(&tail) != 0 or src.pos != compressedSize) return error.BadEnd;
        begin += compressedSize;
        pos += plain;
    }
    if (begin != data.len or pos != out.len) return error.SizeMismatch;
    try check(out,"2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40");
    const target = try std.fs.createFileAbsolute(argv[2], .{.exclusive=true});
    defer target.close();
    try target.writeAll(out);
    try target.sync();
}
