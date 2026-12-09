## Goldens/Core/make_core.gd (foundation lane of the Unity port): what Godot 4.7.2 itself answers for the
## runtime behaviour WolfArena.Core re-implements in C#: GodotJson, GV, GDict, GStr, GMath, Pcg32, GVec2, GVec3,
## GColor and GodotSort, and the user:// file behaviour (FileAccess, DirAccess) the tests' MemoryFileStore copies.
## Every expected value in Goldens/Core/*.json is printed by this script, run by the real Godot.
## It names the Godot game's pin (19eeff1), but only the engine feeds these goldens, not the game's files.
##
## RUN IT with an EMPTY project: it needs no game code, and the game's own project would start the game's
## autoloads (its server client among them) around it:
##   mkdir -p <scratch>/proj && printf 'config_version=5\n' > <scratch>/proj/project.godot
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <scratch>/proj -s <this file> -- <output folder>
## The output folder is an argument, so no machine path is ever written into a golden. It exits 0 only when
## every file was written and Godot printed no error that a case did not expect. Run it again (and commit what
## changed) whenever the engine version changes; when case_table.json changed, also run make_case_table_cs.py
## (GStr's case tables are generated from it: see that script's header).
##
## THE ENCODING. Every golden is plain ASCII JSON with one case per line, so any JSON reader reads it: the C#
## tests never need the code under test (GodotJson) to read their expectations.
##   text   "abc" when every character is printable ASCII, tab, LF or CR, else {"u": [code points]}
##   float  the IEEE-754 bits as 16 hex digits ("3fb999999999999a" is 0.1). float32 results (vectors, colours,
##          randf) are widened to double first. Compare a NaN as "is NaN": its bits are not portable.
##   int64  a decimal string ("-9223372036854775808"); uint32 values, counts and indexes are JSON numbers
##   value  ["nil"] ["bool", b] ["int", "<int64>"] ["float", "<bits>"] ["str", <text>]
##          ["arr", [<value>...]] ["dict", [[<key value>, <value>]...]] in Godot's own key order
##          ["other", "<type>", <text of str(v)>] for the types the JSON-shaped port does not model
##          ["depth", n] (json_parse.json's nested rows only): how many arrays / dictionaries deep it nests
##   log    the error and warning texts Godot printed for that case (seen by a Logger), [] when none
extends SceneTree

const PIN := "19eeff1"
const MAKER := "Goldens/Core/make_core.gd"

## [label, IEEE-754 bits]: the doubles the float goldens are made of, given as bits because GDScript's own
## literal reader is not exact for every decimal text (that reader is what text_number.json documents).
const LADDER := [
	["0", "0000000000000000"], ["-0", "8000000000000000"], ["1", "3ff0000000000000"], ["-1", "bff0000000000000"],
	["2", "4000000000000000"], ["-2", "c000000000000000"], ["0.5", "3fe0000000000000"],
	["-0.5", "bfe0000000000000"], ["0.25", "3fd0000000000000"], ["0.125", "3fc0000000000000"],
	["0.375", "3fd8000000000000"], ["0.1", "3fb999999999999a"], ["-0.1", "bfb999999999999a"],
	["0.2", "3fc999999999999a"], ["0.3", "3fd3333333333333"], ["0.30000000000000004", "3fd3333333333334"],
	["0.7", "3fe6666666666666"], ["0.07", "3fb1eb851eb851ec"], ["0.007", "3f7cac083126e979"],
	["1.1", "3ff199999999999a"], ["1.5", "3ff8000000000000"], ["-1.5", "bff8000000000000"],
	["2.5", "4004000000000000"], ["-2.5", "c004000000000000"], ["3.5", "400c000000000000"],
	["100.5", "4059200000000000"], ["0.05", "3fa999999999999a"], ["0.015", "3f8eb851eb851eb8"],
	["0.045", "3fa70a3d70a3d70a"], ["1.005", "3ff0147ae147ae14"], ["2.675", "4005666666666666"],
	["1.7", "3ffb333333333333"], ["2.3", "4002666666666666"], ["3.14159", "400921f9f01b866e"],
	["3.141592653589793", "400921fb54442d18"], ["6.283185307179586", "401921fb54442d18"],
	["2.718281828459045", "4005bf0a8b145769"], ["0.3333333333333333", "3fd5555555555555"],
	["0.6666666666666666", "3fe5555555555555"], ["16.666666666666668", "4030aaaaaaaaaaab"],
	["0.016666666666666666", "3f91111111111111"], ["33.333333333333336", "4040aaaaaaaaaaab"],
	["45.00000000000001", "4046800000000001"], ["89.99999999999999", "40567fffffffffff"],
	["1.0000000000000002", "3ff0000000000001"], ["0.9999999999999999", "3fefffffffffffff"],
	["7", "401c000000000000"], ["-7", "c01c000000000000"], ["10", "4024000000000000"],
	["60", "404e000000000000"], ["99.99", "4058ff5c28f5c28f"], ["100", "4059000000000000"],
	["999.999", "408f3ffdf3b645a2"], ["1000", "408f400000000000"], ["1234.5678", "40934a456d5cfaad"],
	["-1234.5678901234567", "c0934a4584fd0fdf"], ["123456.789", "40fe240c9fbe76c9"],
	["-123456.789", "c0fe240c9fbe76c9"], ["1234567.891", "4132d687e4189375"], ["12345678.9", "41678c29dccccccd"],
	["123456789012.345", "423cbe991a145852"], ["1e7", "416312d000000000"], ["1.5e8", "41a1e1a300000000"],
	["0.000123456789", "3f202e85be111841"], ["0.0001", "3f1a36e2eb1c432d"], ["0.00001", "3ee4f8b588e368f1"],
	["0.00001234", "3ee9e0fcaf9380fc"], ["0.000001", "3eb0c6f7a0b5ed8d"], ["1e-7", "3e7ad7f29abcaf48"],
	["1.5e-7", "3e8421f5f40d8376"], ["1.23456789e-8", "3e4a831bd7263f7f"], ["5e-5", "3f0a36e2eb1c432d"],
	["1e-10", "3ddb7cdfd9d7bdbb"], ["1e-15", "3cd203af9ee75616"], ["1e-19", "3bfd83c94fb6d2ac"],
	["1e-20", "3bc79ca10c924223"], ["1e-100", "2b2bff2ee48e0530"], ["1e-300", "01a56e1fc2f8f359"],
	["2.2250738585072014e-308", "0010000000000000"], ["1e-310", "000012688b70e62b"],
	["5e-324", "0000000000000001"], ["1e14", "42d6bcc41e900000"], ["123456789012345", "42dc12218377de40"],
	["1e15", "430c6bf526340000"], ["1234567890123456", "43118b54f22aeb00"], ["1e16", "4341c37937e08000"],
	["1e17", "4376345785d8a000"], ["1e18", "43abc16d674ec800"], ["1e19", "43e158e460913d00"],
	["1e20", "4415af1d78b58c40"], ["1e21", "444b1ae4d6e2ef50"], ["1e22", "4480f0cf064dd592"],
	["1e23", "44b52d02c7e14af6"], ["1.5e20", "442043561a882930"], ["1e50", "4a511b0ec57e649a"],
	["1e100", "54b249ad2594c37d"], ["1e300", "7e37e43c8800759c"], ["1.7976931348623157e308", "7fefffffffffffff"],
	["4503599627370495.5", "432fffffffffffff"], ["4503599627370497", "4330000000000001"],
	["9007199254740992", "4340000000000000"], ["9007199254740994", "4340000000000001"],
	["9223372036854774784", "43dfffffffffffff"], ["9223372036854775808", "43e0000000000000"],
	["-9223372036854775808", "c3e0000000000000"], ["18446744073709551616", "43f0000000000000"],
	["0.1234567890123456789", "3fbf9add3746f65f"], ["-0.000001", "beb0c6f7a0b5ed8d"],
	["-1e-7", "be7ad7f29abcaf48"], ["-1e20", "c415af1d78b58c40"], ["-5e-324", "8000000000000001"],
	["-0.30000000000000004", "bfd3333333333334"], ["-3.14159", "c00921f9f01b866e"], ["-60", "c04e000000000000"],
	["-1e15", "c30c6bf526340000"], ["0.95", "3fee666666666666"], ["0.995", "3fefd70a3d70a3d7"],
	["9.995", "4023fd70a3d70a3d"], ["19.5", "4033800000000000"], ["-19.5", "c033800000000000"],
	["0.0625", "3fb0000000000000"], ["inf", "7ff0000000000000"],
	["-inf", "fff0000000000000"], ["nan", "7ff8000000000000"],
	# Added in review round 3 (the server lane's cases): "%.2f" % 10.005 is 10.01 but "%.2f" % 10.555 is 10.55,
	# as the double's exact value decides; 99999.99 is inr_text's.
	["10.005", "4024028f5c28f5c3"], ["10.555", "40251c28f5c28f5c"], ["99999.99", "40f869ffd70a3d71"],
	["-nan", "fff8000000000000"]
]

const NUM_DECIMALS := [-2, -1, 0, 1, 2, 3, 4, 5, 6, 8, 10, 12, 14, 15, 16, 17, 20, 25, 30, 32, 33, 40, 50]
const FLOAT_FORMATS := ["%f", "%.0f", "%.1f", "%.2f", "%.3f", "%.6f", "%.10f", "%.20f", "%10.3f", "%-10.2f|",
	"%+.2f", "%08.2f", "%+08.2f", "%-+9.1f|", "%5.1f", "%s", "%.f", "%3.0f", "%010.4f"]

## Texts read as numbers (String.to_float / to_int / is_valid_* / hex_to_int and the JSON reader).
const NUMBER_TEXTS := ["0", "-0", "+0", "1", "-1", "+1", "01", "007", "00012", "1.", "-1.", ".5", "-.5", "+.5",
	"5.", "1.5", "-1.5", "1.50", "0.1", "0.2", "0.3", "0.30000000000000004", "0.1e1", "1e5", "1E5", "1e+5",
	"1e-5", "1e05", "1.5e2", "-1.5E-2", "123.456e-2", "1e", "1e+", "1e-", "e5", "E5", ".e5", "1.e5", "1..5",
	"1.5.5", "1,5", "1 000", "1_000", "0x1A", "0X1a", "0b101", "1A", "A1", "a1b2c3", "12abc", "abc12", "--5",
	"-+5", "+-5", "-", "+", ".", "", " ", " 12", "12 ", "\t12", "\n12", "12\n", "4 2", "12-3", "1-2-3", "-0.0",
	"inf", "-inf", "+inf", "INF", "nan", "NaN", "-nan", "Infinity", "1e22", "1e23", "8.98846567431158e307",
	"1.7976931348623157e308", "1.7976931348623159e308", "1.8e308", "1e308", "1e309", "1e400", "-1e400",
	"1e511", "1e512", "1e-307", "1e-308", "2.2250738585072011e-308", "2.2250738585072014e-308",
	"4.9406564584124654e-324", "5e-324", "1e-320", "1e-400", "0.000000000000000000000000000001",
	"0.0000000000000000001", "0.000000000000000001", "0.00000000000000001", "1e-19", "1e-18",
	"0.1234567890123456789", "3.14159265358979323846264338327950288", "123456789012345678901234567890",
	"12345678901234567890", "1234567890123456789", "123456789012345678", "9999999999999999",
	"99999999999999999", "9007199254740993", "9007199254740992", "9223372036854775807", "9223372036854775808",
	"-9223372036854775808", "-9223372036854775809", "18446744073709551616", "100000000000000000000000",
	"1.0000000000000002", "0.9999999999999999", "2.675", "1.005", "123456.789", "-1234.5678901234567",
	"16.666666666666668", "0.016666666666666666", "100000000000000000000.0", "0.0000001", "deadbeef",
	"DEADBEEF", "0xdeadbeef", "0xDEADBEEF", "-0x1", "0x", "ffffffffffffffff", "7fffffffffffffff",
	"10000000000000000", "0123456789abcdef", "g", "1.5f", "1d", "\u0661\u0662\u0663", "\uFF11\uFF12",
	"\u00b2", "\u00bd", "1\u00a0000",
	# Added for GStr (STEP 1c): the hex prefix, signs and overflow of hex_to_int and is_valid_hex_number.
	"0x1", "+0x1", "0X1", "x1", "-0x", "-ff", "+ff", "fF", "0xFF", "0xff", "-0xff", "+0xff", "0x-1", "0x+1",
	"0x0x1", "0xg", "0b1", "1_0", "1e+-5", "1e5.5", "00", "-.", "8000000000000000", "-8000000000000000",
	"-8000000000000001", "0x8000000000000000", "-0x8000000000000000", "123456789abcdef0", "fffffffffffffffff",
	# Added in review round 3: to_int past int64. Up to 19 digit characters before the "." it wraps without a word;
	# from 20 (leading zeros count) it checks, prints an error and clamps; a "-" flips the sign while the number
	# is still 0. More in the to_int_fuzz section.
	"9300000000000000000", "9686534645897206983", "-9999999999999999999", "9999999999999999999",
	"09223372036854775808", "00000000000000000009223372036854775808", "-09223372036854775809",
	"-00000000000000000009223372036854775809", "09223372036854775807", "-09223372036854775808",
	"10000000000000000000", "-10000000000000000000", "00000000000000000001", "-00000000000000000001",
	"92233720368547758070", "9223372036854775807.9", "9223372036854775808.0", "x9223372036854775808",
	"9 223 372 036 854 775 808", "18446744073709551615", "-0-1", "0-5", "5-5", "-a5", "1-", "- 5", "a-5"]

## Texts for the JSON reader (valid and invalid); deep nesting is added in _make_json_parse.
const JSON_TEXTS := ["0", "-0", "1", "-1", "1.5", "-1.5", "1e3", "1E3", "1e+3", "1e-3", "1.5e2", "-1.5E-2", "0.1",
	"123456789012345678901234567890", "9007199254740993", "1e400", "-1e400", "1e-400", "true", "false", "null",
	"\"\"", "\"abc\"", "\"a\\\"b\"", "\"\\\\\"", "\"\\/\"", "\"\\b\\f\\n\\r\\t\"", "\"\\u0041\"", "\"\\u00e9\"",
	"\"\\u00E9\"", "\"\\ud83d\\ude00\"", "\"\\uD83D\\uDE00\"", "\"\\ud83d\"", "\"\\ude00\"", "\"\\ud83dx\"",
	"\"\\ud83d\\u0041\"", "\"\\u0000\"", "\"raw \u00e9\"", "\"raw \U01F600\"", "\"tab\there\"", "\"nl\nhere\"",
	"\"\\v\"", "\"\\'\"", "\"\\x41\"", "\"\\u12\"", "\"\\u12G4\"", "\"\\U0001F600\"", "[]", "{}", "[1,2,3]",
	"[ 1 , 2 ]", " \t\n\r[1]\n ", "{\"a\":1,\"b\":[true,false,null],\"c\":{\"d\":\"e\"}}", "{\"b\":1,\"a\":2}",
	"{\"a\":1,\"a\":2}", "{\"a\":1,\"b\":2,\"a\":3}", "[[[[]]]]", "{\"\":1}", "[1.0]", "[1e2]", "[-0.0]",
	"{\"x\":0.30000000000000004,\"y\":1e-19,\"z\":100000000000000000000.0}", "", " ", "[", "]", "{", "}",
	"[1,]", "[1 2]", "{\"a\" 1}", "{\"a\":}", "{a:1}", "{'a':1}", "{\"a\":1,}", "[1,,2]", "01", "1.", ".5",
	"-", "+1", "1e", "1e+", "--1", "0x10", "NaN", "nan", "Infinity", "inf", "-inf", "tru", "True", "nul",
	"\"abc", "[1]x", "[1] [2]", "{\"a\":1}}", "/* c */ 1", "// c\n1", "\"a\" \"b\"", "{\"a\":1 \"b\":2}",
	"[\n1,\n2,\n]", "{\n\"a\": 1,\n\"b\": oops\n}", "\n\n\n[", "[\"multi\nline\" x]", "\u00e9", "{1:2}",
	"{\"a\":1,\n\n\"a\"}", "[1,\n2\n3]", "\"\\u\"", "[\"\\uDC00\\uD800\"]", "[1]\n\n", "{\"a\":[1,{\"b\":2}]}"]

## The % operator: [format, [arguments]]. The last rows fail in Godot (see _fmt and _fmt_typed for what it does).
const FORMATS := [["%s", ["abc"]], ["%s", [1]], ["%s", [1.0]], ["%s", [-0.0]], ["%s", [null]], ["%s", [true]],
	["%s", [[1, 2]]], ["%s", [{"b": 1, "a": 2.5}]], ["%s", [""]], ["%5s|", ["ab"]], ["%-5s|", ["ab"]],
	["%05s|", ["ab"]], ["%2s|", ["abcd"]], ["%s", ["\U01F600"]], ["%3s|", ["\U01F600"]], ["%d", [42]],
	["%d", [-42]], ["%d", [3.7]], ["%d", [-3.7]], ["%d", [0]], ["%d", [-0.0]], ["%5d|", [42]], ["%-5d|", [42]],
	["%05d", [42]], ["%05d", [-42]], ["%+d", [5]], ["%+d", [-5]], ["%+d", [0]], ["%+05d", [5]], ["%-+5d|", [5]],
	["%02d", [5]], ["%02d", [123]], ["%02d", [-5]], ["%06d", [1234]], ["%08d", [-1]], ["%-05d|", [7]],
	["%d", [9223372036854775807]], ["%d", [-9223372036854775807 - 1]], ["%x", [255]], ["%X", [255]],
	["%x", [-255]], ["%04x", [10]], ["%o", [8]], ["%x", [3.9]], ["%ux", [-1]], ["%ud", [-1]],
	["%ux", [-9223372036854775807 - 1]], ["%c", [65]], ["%c", ["Z"]], ["%c", [233]], ["%c", [0x1F600]],
	["%3c|", [65]], ["%-3c|", [65]], ["%%", []], ["100%%", []], ["%d%%", [50]], ["%*d", [5, 42]],
	["%-*d|", [5, 42]], ["%.*f", [2, 3.14159]], ["%*.*f", [8, 3, 3.14159]], ["%0*d", [4, 7]],
	["%s and %s", ["a", "b"]], ["%s:%s:%d:%d:%d:%s", ["t1", "c2", 10, 5.0, 4, "0cc175b9c0f1b6a831c399e269772661"]],
	["%s", ["%d"]], ["%f", [5]], ["%.2f", [5]], ["%5.1f", [3.14159]], ["%5.1f", [-3.14159]], ["%f", [INF]],
	["%5.1f", [NAN]], ["%05.1f", [-INF]], ["%+.1f", [NAN]], ["%.2f", [-0.001]], ["%.0f", [-0.4]],
	["%.1f", [0.05]], ["%.1f", [0.15]], ["%.1f", [0.25]], ["%.2f", [1.005]], ["%.3f", [2.0005]],
	["%dm %02ds", [3, 7]], ["%s/%s", [1, 2]], ["[%s]", [[]]], ["%s", [[[1], {"a": [null]}]]], ["%c", [1.5]],
	["%d", ["x"]], ["%d", []], ["%s %s", ["a"]], ["%s", ["a", "b"]], ["%q", [1]], ["%", [1]], ["abc%", []],
	["%c", [-1]], ["%c", ["ab"]], ["%c", [0xD800]], ["%c", [0x110000]], ["%..2f", [1.0]], ["%*d", ["x", 1]],
	["%d", [null]], ["%f", ["1.5"]], ["%x", [true]], ["% 5d|", [42]],
	# Added for GStr (STEP 1c), from probes of this Godot build. The "u" flag stays on for the rest of the format
	# (Godot never resets it); INT64_MIN keeps one minus sign.
	["%ux %x", [-1, -1]], ["%ud %d", [-1, -1]], ["%5d|", [-9223372036854775807 - 1]],
	["%025d", [-9223372036854775807 - 1]], ["%x", [-9223372036854775807 - 1]], ["%o", [-9223372036854775807 - 1]],
	["%+d", [-9223372036854775807 - 1]], ["%-25d|", [-9223372036854775807 - 1]], ["%uo", [-1]], ["%uX", [-2147483648]],
	["%uX", [-2147483649]], ["%ud", [-9223372036854775807 - 1]], ["%u+d", [-1]], ["%u05d|", [7]], ["%u5x|", [-1]],
	["%ux", [4294967296]], ["%+x", [255]], ["%+05x", [-255]], ["%05x", [-255]], ["%-+05d|", [5]], ["%+-5x|", [-255]],
	["%0-5d|", [42]], ["%00d", [7]], ["%105d|", [1]], ["%-+d|", [0]], ["%+05d", [-5]],
	# %c: a float or an int64 becomes a C int first (x86-64: NaN and floats outside it give INT32_MIN).
	["%c", [4294967361]], ["%c", [1e20]], ["%c", [NAN]], ["%c", [-0.5]], ["%c", [0]], ["%c", [true]], ["%c", [""]],
	["%c", ["\u00e9"]], ["%c", ["\U01F600"]], ["%5c|", ["\U01F600"]], ["%c", [0x10FFFF]], ["%c", [0xDFFF]],
	["%c", [0xE000]], ["%c", [65.9]], ["%c", [2147483648]], ["%c", [-4294967231]],
	["%*d|", [-5, 42]], ["%*d|", [5.7, 42]], ["%.*f", [-1, 3.14]], ["%*s|", [3, "a"]], ["%*d", [4294967301, 1]],
	["%10.3s|", ["abcdef"]], ["%.2d", [5]], ["%.d", [5]], ["%.*f", [40, 1.5]], ["%d", [1e30]], ["%d", [NAN]],
	["%d", [-1e30]], ["%x", [255.9]], ["%x", [-0.5]], ["%f", [1e300]], ["%.40f", [0.1]], ["%.33f", [0.1]],
	["%.50f", [1.0]], ["%uf", [-1.5]], ["%.0f", [0.5]], ["%.0f", [1.5]], ["%.0f", [2.5]], ["%.0f", [-0.5]],
	["%05.1f", [NAN]], ["%-05.1f|", [1.5]], ["%-08.2f|", [-1.5]], ["%+-8.2f|", [1.5]], ["%08.2f", [-INF]],
	["%+f", [INF]], ["%f", [1.0e-7]], ["%f", [9007199254740993]], ["%1.0f", [5.5]], ["%5%|", []], ["%-%|", []],
	["%d", [true]], ["%+s|", ["a"]], ["%0s|", ["a"]], ["%s", [0.1]], ["%s", [1e20]], ["%-5s|", ["\U01F600"]],
	["%05s|", ["\U01F600"]], ["%10", [1]], ["%-", []], ["%.", [1.0]], ["%s%", ["a"]], ["%d %d", [1]], ["%*d", [5]],
	["%*d", []], ["%c", []], ["%f", []], ["%x", []], ["%s", []], ["%", []], ["%i", [1]], ["%e", [1.0]],
	["%g", [1.0]], ["%b", [1]], ["%#x", [1]], ["%ld", [1]], ["%f%%", [1]], ["%d.%d", [1, 2]], ["%.2s|", ["abc"]],
	["%s", [["a\tb"]]], ["%s", [{"k": "v\n\"q\""}]], ["%v", [[1, 2]]], ["%v", [1]],
	# Positional arguments ("%2$s"): "n$" picks argument n for the value and its "*"; the other conversions go on
	# with their own count, and every argument must be used.
	["%1$s", ["a"]], ["%2$s %1$s", ["a", "b"]], ["%1$s %1$s", ["a"]], ["%1$5d|", [7]], ["%$s", ["a"]],
	["%0$s", ["a"]], ["%3$s", ["a", "b"]], ["%1$s %s", ["a", "b"]], ["%s %1$s", ["a"]], ["%2$s", ["a", "b"]],
	["%1$*d", [5, 3]], ["%$", []], ["%5$", [1]], ["%-1$s|", ["ab"]], ["%1$.2f", [1.0]], ["%.2$f", [1.0, 2.0]],
	["%12$s", ["a"]], ["%2$s %s", ["a", "b"]], ["%1$s %2$s %s", ["a", "b"]], ["%1$s %2$s %s", ["a", "b", "c"]],
	["%2$s %s %s", ["a", "b"]], ["%1$1$s", ["a"]], ["%1$%", ["a"]], ["%d %1$d %d", [5, 6]], ["%1$s", []],
	["%2$s %2$s", ["a", "b"]], ["%s %3$s %s %s", ["a", "b", "c"]], ["%.*1$f", [2, 1.5]], ["%2$*d %1$d|", [9, 4]],
	["%2$*d %d|", [3, 4]], ["%*2$d|", [5, 7]], ["%2$.*f %1$d|", [9, 3]], ["%*s %3$s|", [5, "x", "y"]],
	["%1$0$s|", ["a"]], ["%2$0$s|", ["a", "b"]], ["%$s %s", ["a", "b"]], ["%0$s %s", ["a", "b"]],
	["%-1$5s|", ["a"]], ["%1$x %1$X", [255]], ["%1$s%%", ["a"]], ["%2$c %c", [66, 65]], ["%2$*s %1$s|", ["ab", 5]]]
## fmt % value with a value that is not an Array (Godot treats it as [value]). The last rows fail.
const FORMATS_SINGLE := [["%d", 5], ["%s", "x"], ["%.2f", 1.5], ["%s", {"a": 1}], ["%s", null], ["%05.1f", -2.25],
	["%d", 5.5], ["%c", 65], ["%x", -1], ["%s", true],
	["%d", "x"], ["%s %s", 1], ["%q", 2.5], ["%d", null], ["%f", {"a": 1}], ["%x", true]]
## %v with a Vector2 / Vector3 (the port's GVec2 / GVec3): [format, [arguments]].
const FORMATS_VECTOR := [["%v", [Vector2(1.5, 2)]], ["%v", [Vector3(1, 2, 3)]], ["%5.1v|", [Vector2(1.25, -2)]],
	["%-7.2v|", [Vector3(-0.5, 0.125, 3)]], ["%07.1v", [Vector2(-1.5, NAN)]], ["%+v", [Vector2(-1, 1)]],
	["%.0v", [Vector2(0.5, 1.5)]], ["%v", [Vector2(INF, -INF)]], ["%s %v", ["a", Vector2(1, 2)]], ["%.10v", [Vector2(0.1, 1e20)]],
	["%1$v %1$v", [Vector3(-1, -2, -3)]], ["%*.*v", [9, 3, Vector2(3.14159, -2.5)]], ["%v %v", [Vector2(1, 2)]]]

const SEEDS := [0, 1, 7, 42, 12345, 1234567890123456789, 0x0123456789ABCDEF, -9223372036854775807 - 1, -1]
const RNG_CALLS := [["randi", []], ["randf", []], ["randf_range", [-8.0, 8.0]], ["randf_range", [0.8, 1.25]],
	["randf_range", [-1.0, 1.0]], ["randf_range", [2.5, 5.0]], ["randf_range", [5.0, -5.0]],
	["randf_range", [3.0, 3.0]], ["randf_range", [-12.0, 12.0]], ["randi_range", [0, 9]], ["randi_range", [-5, 5]],
	["randi_range", [1, 1]], ["randi_range", [10, 1]], ["randi_range", [2, 5]], ["randi_range", [-100, -90]],
	["randi_range", [0, 2147483647]], ["randi_range", [-2147483648, 2147483647]], ["randfn", [0.0, 1.0]],
	["randfn", [10.0, 2.0]], ["randfn", [-3.0, 0.5]], ["rand_weighted", [[1.0, 2.0, 3.0, 0.0, 4.0]]],
	["rand_weighted", [[0.0, 0.0, 1.0]]], ["rand_weighted", [[0.25]]], ["rand_weighted", [[0.1, 0.2, 0.3, 0.4]]]]
const RNG_CYCLE := [["randi", []], ["randf", []], ["randf_range", [-8.0, 8.0]], ["randi_range", [0, 9]],
	["randfn", [0.0, 1.0]], ["rand_weighted", [[1.0, 2.0, 3.0]]], ["randi_range", [5, 5]],
	["randf_range", [1.0, 1.0]]]

const V2S := [[0, 0], [1, 0], [0, 1], [3, 4], [-3, 4], [-1, -1], [0.1, 0.2], [-2.5, 7.25], [1e-20, 0], [1e20, 1e20],
	[100, -0.001], [0.70710678, 0.70710678], [-0.0, -1]]
const V2W := [[1, 0], [3, 4], [-2.5, 7.25], [0, 0], [0.1, 0.2]]
const V3S := [[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, -1], [1, 2, 3], [-3, 4, 12], [0.1, 0.2, 0.3], [1e-20, 0, 0],
	[1e20, 1e20, 1e20], [-2.5, 0, 7.25]]
const V3W := [[1, 0, 0], [0, 0, -1], [1, 2, 3], [0, 0, 0], [-0.5, 0.25, 2]]
const ANGLES := [0.0, PI / 2, -PI / 4, PI, 1.0, 10.0, TAU, -3.0]
const TS := [0.0, 0.25, 0.5, 1.0, 1.5, -0.5, 0.1]
const LIMITS := [0.0, 1.0, 2.5, -1.0]
const GAME_COLORS := ["2c5aa6", "2f63b0", "3d8a52", "4f3122", "5e3a26", "67b2e6", "7dc3ec", "a63f2c", "b8221c",
	"c0362c", "c81e1e", "e27a24", "e4d5aa", "e6b422", "e6eaf0", "e8892e", "e8b71a", "eb9a32", "f0a818", "f2c200"]
const AMOUNTS := [0.0, 0.1, 0.25, 0.5, 1.0, 1.5, -0.5]
## The edge vectors: infinities, NaN, squares past float32 (3e38) and under it (1e-30), -0.0, and a length
## within is_normalized()'s UNIT_EPSILON (0.001) of 1 but not within CMP_EPSILON.
const V2E := [[INF, 0], [NAN, 1], [-INF, -INF], [3e38, 3e38], [1e-30, 1e-30], [-0.0, 0.0], [1e-6, -1e-6],
	[0.6, 0.8], [-0.5, 2.5], [0.6, 0.8004]]
const V3E := [[INF, 0, 0], [0, NAN, 0], [-INF, 1, INF], [3e38, 3e38, 3e38], [1e-30, 0, 1e-30], [-0.0, 0.0, -0.0],
	[1e-6, 0, 0], [2, -3, 6], [-0.5, 1.5, -2.5], [0.6, 0, 0.8004]]
## [a, b]: Vector2(a).is_equal_approx(Vector2(b)) both ways (and Vector3 with a third component 0.5).
const APPROX := [[[1, 1], [1.000001, 1]], [[1, 1], [1.00002, 1]], [[1e-6, 0], [0, 0]], [[2e-5, 0], [0, 0]],
	[[100000, 0], [100000.5, 0]], [[100000, 0], [100002, 0]], [[INF, 0], [INF, 0]], [[NAN, 0], [NAN, 0]],
	[[-INF, 1], [INF, 1]], [[0, 0], [-0.0, 0]], [[1e-30, 1], [0, 1]]]
## The normals Vector3.slide() gets (each one normalized: a debug build checks that, a release build does not).
const SLIDE_NORMALS := [[0, 1, 0], [1, 0, 0], [0, 0, -1], [0.6, 0, 0.8]]
## Colors whose channels to_html() cannot hold: NaN, the infinities, past int32 once times 255, halfway cases.
const COLOR_EDGES := [[NAN, INF, -INF, 1e10], [-1e10, -0.0, 1e-10, 3e9],
	[2147483647.0, 2147483648.0, -2147483649.0, 0.5], [254.5 / 255.0, 0.5 / 255.0, 1.0 - 0.5 / 255.0, 1.0 + 0.5 / 255.0]]
## files.json: the folder the steps work in (inside the run's own user folder, XDG_DATA_HOME) and the steps,
## [op, name, data] in order. write: FileAccess.open(WRITE) + store_string(data); write_bytes: + store_buffer;
## read: get_as_text() (null when FileAccess.open fails); read_bytes: get_buffer(get_length()) as hex (null the
## same); exists: FileAccess.file_exists; rename: DirAccess.rename_absolute(name, data); remove:
## DirAccess.remove_absolute; list: DirAccess.get_files_at; make_dir: DirAccess.make_dir_absolute.
const FS := "user://wa_files_probe"
const FILE_STEPS := [
	["write", "a.txt", "one"], ["write", "b.txt", "two"], ["rename", "a.txt", "b.txt"], ["read", "b.txt", null],
	["exists", "a.txt", null], ["rename", "missing.txt", "c.txt"], ["rename", "b.txt", "b.txt"],
	["remove", "missing.txt", null], ["write", "c.txt", "three"], ["write", "c.txt", "3"], ["read", "c.txt", null],
	["remove", "c.txt", null], ["exists", "c.txt", null], ["remove", "c.txt", null],
	["write_bytes", "bom.txt", [0xEF, 0xBB, 0xBF, 0x78]], ["read", "bom.txt", null],
	["write_bytes", "nul.txt", [0x61, 0, 0x62]], ["read", "nul.txt", null], ["read_bytes", "nul.txt", null],
	["write_bytes", "bad.txt", [0x61, 0xFF, 0x62, 0xC3]], ["read", "bad.txt", null],
	["write", "uni.txt", "\u00e9\U01F600"], ["read_bytes", "uni.txt", null], ["read", "uni.txt", null],
	["write", "empty.txt", ""], ["read", "empty.txt", null], ["read_bytes", "empty.txt", null],
	["read", "missing.txt", null], ["read_bytes", "missing.txt", null], ["exists", "missing.txt", null],
	["make_dir", "sub", null], ["write", "sub/x.txt", "x"], ["write", ".hidden", "h"], ["write", "Z.txt", "z"],
	["write", "\u00e9.txt", "e"], ["write", "10.txt", "10"], ["write", "9.txt", "9"], ["write", "a.TXT", "A"],
	["list", "", null], ["list", "sub", null], ["list", "nodir", null], ["exists", "sub", null], ["read", "sub", null],
	["rename", "sub/x.txt", "y.txt"], ["rename", "y.txt", "sub/y.txt"], ["list", "sub", null], ["list", "", null],
	["remove", "sub/y.txt", null], ["exists", "sub/y.txt", null]]

## Dictionary scripts: each step's return value and the dictionary after it, in Godot's order.
const GDICT_SCRIPTS := [
	[["set", "b", 1], ["set", "a", 2], ["set", "c", 3], ["keys"], ["values"]],
	[["set", "a", 1], ["set", "b", 2], ["set", "a", 3], ["keys"]],
	[["set", "a", 1], ["set", "b", 2], ["erase", "a"], ["set", "a", 4], ["erase", "zz"], ["keys"]],
	[["set", "x", 1], ["set", "y", 2], ["merge", {"z": 3, "x": 9}, false], ["merge", {"y": 8, "w": 7}, true], ["keys"]],
	[["set", "a", 1], ["clear"], ["set", "b", 2], ["set", "a", 3], ["size"]],
	[["set", "k", 1], ["get", "k", 0], ["get", "missing", "def"], ["has", "k"], ["has", "K"], ["size"], ["is_empty"]],
	[["set", "n", null], ["has", "n"], ["get", "n", 5], ["erase", "n"], ["has", "n"], ["is_empty"]],
	[["set", "", 1], ["set", " ", 2], ["set", "\U01F600", 3], ["set", "\uFF01", 4], ["keys"]],
	[["set", "a", {"inner": [1, 2]}], ["set", "b", 1.5], ["duplicate", false], ["duplicate", true]]]


class Cap extends Logger:
	## Every error and warning text Godot reports while the goldens are made.
	var got: Array = []

	func _log_error(_function: String, _file: String, _line: int, code: String, rationale: String,
			_editor_notify: bool, _error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		got.append(rationale if rationale != "" else code)

	func _log_message(_message: String, _error: bool) -> void:
		pass


var _out := ""
var _cap: Cap
var _index := {}
var _failed := false
var _two63 := 0.0
var _maker := ""


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path <empty project> -s make_core.gd -- <output folder>")
		quit(2)
		return
	_out = args[0]
	DirAccess.make_dir_recursive_absolute(_out)
	_cap = Cap.new()
	OS.add_logger(_cap)
	_two63 = fb("43e0000000000000")
	if F(0.1 + 0.2) != "3fd3333333333334" or F(fb("3fb999999999999a")) != "3fb999999999999a":
		_fail("the float bit helpers are wrong")
	var makers := [_make_float_text, _make_text_number, _make_json_stringify, _make_json_parse, _make_variant,
		_make_gdict, _make_string, _make_case_table, _make_format, _make_math, _make_rng, _make_vector,
		_make_color, _make_sort, _make_files]
	for m: Callable in makers:
		_maker = m.get_method()
		m.call()
		var stray := _take()
		if not stray.is_empty():
			_fail("%s: Godot printed errors no case expected: %s" % [m.get_method(), str(stray)])
	var files := _index.size()
	var total := 0
	for k in _index:
		total += int(_index[k])
	_write_index()
	var stray := _take()
	if not stray.is_empty():
		_fail("_write_index: Godot printed errors: %s" % str(stray))
	OS.remove_logger(_cap)
	print("make_core: %d golden files and index.json, %d cases, failed=%s" % [files, total, str(_failed)])
	quit(1 if _failed else 0)


func _fail(why: String) -> void:
	_failed = true
	printerr("make_core: " + why)


## The texts the Logger saw since the last call, as golden texts.
func _take() -> Array:
	var out := []
	for g in _cap.got:
		out.append(T(String(g)))
	_cap.got.clear()
	return out


## Before a case whose log is taken: nothing may be waiting. A text waiting here was printed by code between two
## cases (a case that did not take its log), so the run fails rather than drop it. (Review round 3: a bare _take()
## here once dropped the error of raw_to_base64 of an empty array, the base64_encode case before it.)
func _quiet() -> void:
	var stray := _take()
	if not stray.is_empty():
		_fail("%s: Godot printed errors no case took: %s" % [_maker, str(stray)])


# --- the encoding --------------------------------------------------------------------------------------------

static func T(s: String) -> Variant:
	for i in s.length():
		var c := s.unicode_at(i)
		if c != 9 and c != 10 and c != 13 and (c < 32 or c > 126):
			var cps := []
			for j in s.length():
				cps.append(s.unicode_at(j))
			return {"u": cps}
	return s


static func F(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


static func fb(hex: String) -> float:
	var b := hex.hex_decode()
	b.reverse()
	return b.decode_double(0)


static func N(x: Variant) -> Variant:
	return F(x) if typeof(x) == TYPE_FLOAT else x


static func V(v: Variant) -> Array:
	match typeof(v):
		TYPE_NIL:
			return ["nil"]
		TYPE_BOOL:
			return ["bool", v]
		TYPE_INT:
			return ["int", str(v)]
		TYPE_FLOAT:
			return ["float", F(v)]
		TYPE_STRING:
			return ["str", T(v)]
		TYPE_ARRAY:
			var a := []
			for e in v:
				a.append(V(e))
			return ["arr", a]
		TYPE_DICTIONARY:
			var d := []
			for k in v:
				d.append([V(k), V(v[k])])
			return ["dict", d]
	return ["other", type_string(typeof(v)), T(str(v))]


static func FV2(v: Vector2) -> Array:
	return [F(v.x), F(v.y)]


static func FV3(v: Vector3) -> Array:
	return [F(v.x), F(v.y), F(v.z)]


static func FC(c: Color) -> Array:
	return [F(c.r), F(c.g), F(c.b), F(c.a)]


static func FL(list: Array) -> Array:
	var out := []
	for x in list:
		out.append(F(x))
	return out


func _fits_i64(x: float) -> bool:
	return is_finite(x) and x >= -_two63 and x < _two63


## The % with an untyped operand (a Variant): the editor (PLAN 3.5's reference build) and a debug build stop the
## script function at an error ("<error> in operator '%'."), so _fmt returns null. A release build does not stop;
## what it gives then depends on the types the same % saw on its first run (the format unchanged and
## "String formatting error: <error>.", or the error's own text with no log), so no golden pins it.
func _fmt(f: String, a: Variant) -> Variant:
	return f % a


## The typed % (a String format and an Array, or a value of a known type): Godot's validated operator, the same in
## the editor, a debug and a release build: an error logs "String formatting error: <error>." and gives the format
## unchanged, and the script goes on. The game's "text %d" % [x] is this one (an Array literal is typed).
func _fmt_typed(f: String, a: Array) -> String:
	return f % a


## _fmt_typed for a value that is not an Array, through a typed parameter of its own type.
func _fmt_typed_single(f: String, v: Variant) -> Variant:
	match typeof(v):
		TYPE_NIL:
			return _fmt_nil(f)
		TYPE_BOOL:
			return _fmt_bool(f, v)
		TYPE_INT:
			return _fmt_int(f, v)
		TYPE_FLOAT:
			return _fmt_float(f, v)
		TYPE_STRING:
			return _fmt_str(f, v)
		TYPE_DICTIONARY:
			return _fmt_dict(f, v)
	_fail("_fmt_typed_single: no typed % for a value of type " + type_string(typeof(v)))
	return null


func _fmt_nil(f: String) -> String:
	return f % null


func _fmt_bool(f: String, v: bool) -> String:
	return f % v


func _fmt_int(f: String, v: int) -> String:
	return f % v


func _fmt_float(f: String, v: float) -> String:
	return f % v


func _fmt_str(f: String, v: String) -> String:
	return f % v


func _fmt_dict(f: String, v: Dictionary) -> String:
	return f % v


func _eq(a: Variant, b: Variant) -> Variant:
	return a == b


func _ne(a: Variant, b: Variant) -> Variant:
	return a != b


func _json_back(text: String) -> Variant:
	var j := JSON.new()
	if j.parse(text) == OK and typeof(j.data) == TYPE_FLOAT:
		return F(j.data)
	return null


func _write(name: String, header: Dictionary, sections: Dictionary) -> void:
	var vi := Engine.get_version_info()
	var head := {"about": header.get("about", ""), "godot": "%d.%d.%d.%s.%s.%s" % [vi.major, vi.minor, vi.patch,
		vi.status, vi.build, String(vi.hash).left(9)], "pin": PIN, "maker": MAKER}
	for k in header:
		if k != "about":
			head[k] = header[k]
	var lines := PackedStringArray(["{"])
	for k in head:
		lines.append("%s: %s," % [JSON.stringify(k), JSON.stringify(head[k], "", false)])
	var keys := sections.keys()
	var total := 0
	for si in keys.size():
		var rows: Array = sections[keys[si]]
		total += rows.size()
		lines.append(JSON.stringify(keys[si]) + ": [")
		for i in rows.size():
			lines.append(JSON.stringify(rows[i], "", false) + ("," if i < rows.size() - 1 else ""))
		lines.append("]" + ("," if si < keys.size() - 1 else ""))
	lines.append("}")
	var text := "\n".join(lines) + "\n"
	for i in text.length():
		if text.unicode_at(i) > 126:
			_fail("%s is not ASCII at %d" % [name, i])
			break
	var f := FileAccess.open(_out.path_join(name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + name)
		return
	f.store_string(text)
	f.close()
	_index[name] = total


func _write_index() -> void:
	var rows := []
	var total := 0
	for k in _index:
		rows.append([k, _index[k]])
		total += int(_index[k])
	_write("index.json", {"about": "Each golden file of Goldens/Core and how many cases (rows) it holds.",
		"total": total}, {"files": rows})


# --- float_text.json: how Godot spells a double --------------------------------------------------------------

func _make_float_text() -> void:
	var rows := []
	for row in LADDER:
		var x: float = fb(row[1])
		var c := {"label": row[0], "x": row[1], "str": T(str(x)), "json": T(JSON.stringify(x)),
			"json_full": T(JSON.stringify(x, "", true, true)), "num": T(String.num(x)),
			"num_scientific": T(String.num_scientific(x))}
		var nd := []
		for d in NUM_DECIMALS:
			nd.append(T(String.num(x, d)))
		c["num_d"] = nd
		var fm := []
		for f in FLOAT_FORMATS:
			var o: Variant = _fmt(f, [x])
			fm.append(T(o) if o != null else null)
		c["fmt"] = fm
		if _fits_i64(x):
			c["int"] = str(int(x))
			c["fmt_d"] = T(str(_fmt("%d", [x])))
		c["str_back"] = F(str(x).to_float())
		c["num_back"] = F(String.num(x).to_float())
		c["json_back"] = _json_back(JSON.stringify(x))
		c["json_full_back"] = _json_back(JSON.stringify(x, "", true, true))
		c["log"] = _take()
		rows.append(c)
	_write("float_text.json", {"about": "How Godot spells a double x (bits): str(x), JSON.stringify(x) and with " +
		"full_precision, String.num(x) and String.num(x, d) for each d of num_decimals, x through each format of " +
		"fmt_formats (the % operator), int(x) and %d of x when x fits an int64, and the double Godot reads back " +
		"from its own texts (str_back = str(x).to_float(), json_back = the JSON reader, null when it fails).",
		"num_decimals": NUM_DECIMALS, "fmt_formats": FLOAT_FORMATS}, {"cases": rows})


# --- text_number.json: how Godot reads a number --------------------------------------------------------------

func _make_text_number() -> void:
	var rows := []
	for t: String in NUMBER_TEXTS:
		_quiet()
		var c := {"t": T(t), "to_float": F(t.to_float()), "valid_float": t.is_valid_float(),
			"to_int": str(t.to_int()), "valid_int": t.is_valid_int(), "valid_hex": t.is_valid_hex_number(false),
			"valid_hex_prefix": t.is_valid_hex_number(true)}
		c["log"] = _take()
		c["hex_to_int"] = str(t.hex_to_int())
		c["hex_log"] = _take()
		var j := JSON.new()
		var ok := j.parse(t) == OK
		c["json_ok"] = ok
		c["json"] = V(j.data) if ok else ["nil"]
		c["json_line"] = j.get_error_line()
		c["json_msg"] = T(j.get_error_message())
		c["json_log"] = _take()
		rows.append(c)
	var fuzz := []
	for t: String in _to_int_texts():
		_quiet()
		var v := t.to_int()
		var got := _take()
		var w := int(t)
		if w != v or _take() != got:
			_fail("to_int_fuzz: int(%s) is not %s.to_int()" % [t, t])
		fuzz.append([T(t), str(v), got])
	_write("text_number.json", {"about": "How Godot reads a text t as a number: t.to_float() (bits), " +
		"is_valid_float(), to_int() (int64), is_valid_int(), is_valid_hex_number(false / true), hex_to_int(), " +
		"and the JSON reader on t (json_ok, the value, the error line and message, json_log = what it printed); " +
		"log = what Godot printed for the first ones, hex_log for hex_to_int. " +
		"to_int_fuzz: [t, t.to_int(), log] (int(t) gives the same) for texts around int64's limits: digits with " +
		"signs, zeros and other characters before, inside and after them, and seeded random ones."},
		{"cases": rows, "to_int_fuzz": fuzz})


## Texts for to_int_fuzz: int64's limits with things around and inside them, then seeded random texts.
func _to_int_texts() -> Array:
	var texts := []
	var seen := {}
	var add := func(t: String) -> void:
		if not seen.has(t):
			seen[t] = true
			texts.append(t)
	for d: String in ["9223372036854775807", "9223372036854775808", "9223372036854775809", "9300000000000000000",
			"9999999999999999999", "18446744073709551616", "99999999999999999999", "922337203685477580"]:
		for pre: String in ["", "0", "00", "-", "-0", "--", "0-", "x", "-x", " ", "+", "a-"]:
			for post: String in ["", "x", ".5", "x0", "0", "-"]:
				add.call(pre + d + post)
	for d: String in ["9300000000000000000", "19223372036854775808"]:
		for i in range(1, d.length()):
			for ch: String in ["x", "-"]:
				add.call(d.left(i) + ch + d.substr(i))
				add.call("-" + d.left(i) + ch + d.substr(i))
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261206
	var alphabet := "0123456789".repeat(6) + "-x .,+e"
	for n in 600:
		var t := ""
		for k in rng.randi_range(15, 26):
			t += alphabet[rng.randi_range(0, alphabet.length() - 1)]
		add.call(t)
	for n in 400:
		var t := ""
		for k in rng.randi_range(18, 21):
			t += str(rng.randi_range(0, 9))
		if rng.randi_range(0, 9) < 3:
			t = "-" + t
		if rng.randi_range(0, 9) < 2:
			t = "0".repeat(rng.randi_range(1, 3)) + t
		add.call(t)
	return texts


# --- json_stringify.json ---------------------------------------------------------------------------------------

func _json_values() -> Array:
	var v: Array = [null, true, false, 0, 1, -1, 7, 42, 255, 1000, 2147483647, 2147483648, -2147483648, 4294967295,
		9007199254740993, 9223372036854775807, -9223372036854775807 - 1]
	for row in LADDER:
		v.append(fb(row[1]))
	v.append_array(["", "abc", "Wolf Arena", "quote\"in", "back\\slash", "slash/here", "tab\there", "new\nline",
		"cr\rhere", "\b\f", "bell" + String.chr(7), "vt" + String.chr(11), "esc" + String.chr(27),
		"del" + String.chr(127), "unit" + String.chr(31), "nbsp" + String.chr(0xA0), "caf\u00e9", "na\u00efve",
		"\u65e5\u672c\u8a9e", "\U01F600", "a\U01F600b", "\U01F468\u200D\U01F469\u200D\U01F467", "\u2028\u2029",
		"\uFEFFbom", String.chr(0xFFFD), String.chr(0x10FFFF), "</script>", "{\"json\": [1]}", "  spaced  ",
		"%d %s", "\\u0041", "\\"])
	v.append_array([[], [1], [1, 2, 3], [1.0, 2.5, -0.0], [null, true, "x"], [[], [[]]], [{}], [[1, [2, [3]]]],
		["a", 1, 1.0, null, false], [0.1, 0.1 + 0.2, 1.0 / 3.0]])
	v.append_array([{}, {"a": 1}, {"b": 1, "a": 2}, {"z": 1, "a": {"y": 2, "b": 3}}, {"": 0},
		{"A": 1, "a": 2, "_": 3, "1": 4, "10": 5, "2": 6, "B": 7, " ": 8, "~": 9},
		{"e": 1, "\u00e9": 2, "f": 3, "\U01F600": 4, "\uFF01": 5, "E": 6, "\u00ff": 7, "\u0100": 8},
		{"key with space": 1, "key\"quote": 2, "key\nnl": 3, "key\\bs": 4},
		{"x": 1.0, "y": -0.0, "z": 0.1, "w": 1e15, "v": 0.1 + 0.2},
		{"arr": [{"b": 1, "a": 2}, [{"d": [], "c": {}}]]},
		{"settings_version": 11, "music": 0.8, "sfx": 1.0, "sens_x": 1.25, "fov": 75.0, "name": "WOLF",
			"graphics": "MEDIUM", "graphics_auto": true, "hud": {"scale": 1.0, "opacity": 0.85}, "keys": [],
			"outfit": "night", "ratio": 0.1 + 0.2, "neg": -12.5},
		{"coins": 1500.0, "kills": 12, "level": 3.0, "best": 0.0, "id": "a1b2"}])
	var d := {}
	d["b"] = 1
	d["a"] = 2
	d.erase("b")
	d["b"] = 3
	d["c"] = {"z": 1, "y": 2}
	v.append(d)
	return v


func _make_json_stringify() -> void:
	var rows := []
	for v in _json_values():
		var compact := JSON.stringify(v)
		var c := {"v": V(v), "compact": T(compact), "unsorted": T(JSON.stringify(v, "", false)),
			"tab": T(JSON.stringify(v, "\t")), "tab_unsorted": T(JSON.stringify(v, "\t", false)),
			"space2": T(JSON.stringify(v, "  ")), "full": T(JSON.stringify(v, "", true, true)),
			"full_tab_unsorted": T(JSON.stringify(v, "\t", false, true))}
		var j := JSON.new()
		var ok := j.parse(compact) == OK
		c["reparse_ok"] = ok
		if ok:
			c["reparsed"] = V(j.data)
			c["restringified"] = T(JSON.stringify(j.data))
		c["log"] = _take()
		rows.append(c)
	var others := []
	for v in [Vector2(1, 2), Vector2(0.5, -0.25), Vector3(1.5, -2, 0), Vector2i(3, 4), Color(1, 0.5, 0, 1),
			&"name", NodePath("a/b"), PackedByteArray([1, 2, 255]), PackedInt32Array([1, -2]),
			PackedInt64Array([9007199254740993]), PackedFloat32Array([0.5, 0.1]), PackedFloat64Array([0.1, 1.0]),
			PackedStringArray(["a", "b"]), {1: "a", 2: "b"}, {1.5: 1, 2.0: 2}, {true: 1}, {null: 1},
			{Vector2(1, 2): 1}, {&"sn": 1, "s": 2}, Rect2(1, 2, 3, 4), [Vector2(1, 2), &"x"]]:
		others.append({"type": type_string(typeof(v)), "v": V(v), "str": T(str(v)),
			"compact": T(JSON.stringify(v)), "unsorted": T(JSON.stringify(v, "", false)),
			"tab": T(JSON.stringify(v, "\t")), "log": _take()})
	_write("json_stringify.json", {"about": "JSON.stringify(v) of JSON-shaped values: compact (indent \"\", " +
		"sort_keys true), unsorted (sort_keys false), tab (indent \"\\t\"), tab_unsorted, space2 (indent two " +
		"spaces), full (full_precision), full_tab_unsorted; then the JSON reader on compact (reparse_ok, its " +
		"value: every number a float) and JSON.stringify of that value (restringified). others: what Godot " +
		"writes for types the JSON-shaped port does not model (documentation)."},
		{"cases": rows, "others": others})


# --- json_parse.json -----------------------------------------------------------------------------------------

func _make_json_parse() -> void:
	var texts: Array = JSON_TEXTS.duplicate()
	for n in [100, 511, 512, 513, 1023, 1024, 1025]:
		texts.append("[".repeat(n) + "]".repeat(n))
	texts.append("{\"a\":".repeat(600) + "1" + "}".repeat(600))
	var rows := []
	for ti in texts.size():
		var text: String = texts[ti]
		var deep := ti >= JSON_TEXTS.size()
		_quiet()
		var j := JSON.new()
		var err := j.parse(text)
		var c := {"t": T(text), "ok": err == OK, "line": j.get_error_line(), "msg": T(j.get_error_message()),
			"data": _depth_value(j.data) if deep else V(j.data), "log": _take()}
		var ps: Variant = JSON.parse_string(text)
		c["parse_string"] = _depth_value(ps) if deep else V(ps)
		c["parse_string_log"] = _take()
		rows.append(c)
	_write("json_parse.json", {"about": "JSON.new().parse(t): ok, the error line and message (line 0 and \"\" " +
		"when ok), the data; JSON.parse_string(t) (null when t is not JSON) and what it printed. The deeply " +
		"nested texts (the last rows) give [\"depth\", n] for their data: how many arrays / dictionaries deep it is."},
		{"cases": rows})


## ["depth", n]: how deep a value nests, counted without recursion (GDScript's call stack is 1024 deep).
static func _depth_value(v: Variant) -> Array:
	if typeof(v) != TYPE_ARRAY and typeof(v) != TYPE_DICTIONARY:
		return V(v)
	var n := 0
	while typeof(v) == TYPE_ARRAY or typeof(v) == TYPE_DICTIONARY:
		n += 1
		if v.is_empty():
			break
		v = v[0] if typeof(v) == TYPE_ARRAY else v.values()[0]
	return ["depth", n]


# --- variant.json: str(), int(), float(), bool(), truthiness, typeof, == ---------------------------------------

func _make_variant() -> void:
	var vals: Array = [null, true, false, 0, 1, -1, 2, 42, -7, 1000, 2147483648, 9007199254740993,
		9223372036854775807, -9223372036854775807 - 1, 0.0, -0.0, 0.5, -0.5, 1.0, -1.0, 1.5, -1.5, 2.5, 0.1 + 0.2,
		1.0 / 3.0, 3.7, -3.7, 0.1, 1e15, fb("4341c37937e08000"), fb("4415af1d78b58c40"), fb("3bfd83c94fb6d2ac"),
		fb("3e7ad7f29abcaf48"), fb("43e0000000000000"), fb("c3e0000000000000"), fb("43dfffffffffffff"), INF,
		-INF, NAN, "", "0", "1", "-1", "12", "12.7", "-12.7", " 4 ", "abc", "a1b2", "1e3", "0x1F", "false",
		"true", " ", "null", "\U01F600", "caf\u00e9", [], [0], [null], ["a", 1.0], [[1, 2.5], {"k": "v"}], {},
		{"a": null}, {"b": 1, "a": [1.5, "x"]}, {"k": {"n": -0.0}}, {"s": "q\"uote", "e": ""}]
	var rows := []
	for v in vals:
		var c := {"v": V(v), "type": typeof(v), "str": T(str(v)), "truthy": true if v else false}
		match typeof(v):
			TYPE_BOOL, TYPE_INT, TYPE_FLOAT:
				c["bool"] = bool(v)
				c["float"] = F(float(v))
				if typeof(v) != TYPE_FLOAT or _fits_i64(v):
					c["int"] = str(int(v))
				else:
					c["int_x86"] = str(int(v))
			TYPE_STRING:
				c["int"] = str(int(v))
				c["float"] = F(float(v))
		c["log"] = _take()
		rows.append(c)
	var pairs := []
	for p in [[1, 1.0], [1, 1.5], [0, -0.0], [0.0, -0.0], [1, "1"], [1, true], [0, false], [true, 1.0],
			[null, null], [null, 0], [null, false], [null, ""], [null, []], [null, {}], ["a", "a"], ["a", "A"],
			["", ""], ["1", 1], [[1], [1]], [[1], [1.0]], [[1, 2], [2, 1]], [[1, 2], [1, 2, 3]],
			[{"a": 1}, {"a": 1}], [{"a": 1}, {"a": 1.0}], [{"a": 1, "b": 2}, {"b": 2, "a": 1}],
			[{"a": 1}, {"a": 1, "b": 2}], [NAN, NAN], [[NAN], [NAN]], [{"a": NAN}, {"a": NAN}], [INF, INF],
			[[[]], [[]]], [[null], [null]], [1.0, 1], [[1.0], [1]], [{"a": [1]}, {"a": [1.0]}], [[], {}],
			["", []], [0.1 + 0.2, 0.3], [9007199254740993, fb("4340000000000000")], [[0.0], [-0.0]],
			[{"a": 0}, {"a": false}], [true, "true"]]:
		_quiet()
		pairs.append({"a": V(p[0]), "b": V(p[1]), "eq": _eq(p[0], p[1]), "ne": _ne(p[0], p[1]), "log": _take()})
	_write("variant.json", {"about": "Godot's Variant rules for JSON-shaped values: typeof(v), str(v), the " +
		"truthiness of `if v:` (truthy), and for bool / int / float / String: bool(v), int(v), float(v) (int_x86: " +
		"int() of a float outside int64, C++ undefined, here the x86-64 answer); pairs: a == b and a != b (null " +
		"when Godot stopped with an error, see log)."}, {"values": rows, "pairs": pairs})


# --- gdict.json: Dictionary order -----------------------------------------------------------------------------

func _make_gdict() -> void:
	var rows := []
	for script: Array in GDICT_SCRIPTS:
		var d := {}
		var steps := []
		for op: Array in script:
			var ret: Variant = null
			match String(op[0]):
				"set":
					d[op[1]] = op[2]
				"erase":
					ret = d.erase(op[1])
				"merge":
					d.merge(op[1], op[2])
				"clear":
					d.clear()
				"get":
					ret = d.get(op[1], op[2])
				"has":
					ret = d.has(op[1])
				"keys":
					ret = d.keys()
				"values":
					ret = d.values()
				"size":
					ret = d.size()
				"is_empty":
					ret = d.is_empty()
				"duplicate":
					ret = d.duplicate(op[1])
			var enc := [op[0]]
			for i in range(1, op.size()):
				enc.append(V(op[i]))
			steps.append({"op": enc, "ret": V(ret), "after": V(d), "unsorted": T(JSON.stringify(d, "", false))})
		rows.append(steps)
	_write("gdict.json", {"about": "Dictionary scripts, one per row: each step's op (its arguments as values), " +
		"what it returned, the dictionary after it (keys in Godot's order) and JSON.stringify(d, \"\", false)."},
		{"scripts": rows})


# --- string.json ------------------------------------------------------------------------------------------------

func _make_string() -> void:
	var S := {}
	var rows := []
	for s: String in ["", "a", "abc", "Wolf Arena", "The quick brown fox jumps over the lazy dog", "\u00e9",
			"caf\u00e9", "na\u00efve", "\u00dcn\u00efc\u00f6d\u00e9", "\u65e5\u672c\u8a9e", "\U01F600", "a\U01F600b",
			"\U01F468\u200D\U01F469\u200D\U01F467", String.chr(1), "line\nbreak", "tab\there", "x".repeat(1000),
			"lw-arena|0123456789abcdef|not-a-secret", "\u0939\u093f\u0928\u094d\u0926\u0940", "\u00df", "\uFFFD",
			String.chr(0x10FFFF), "MiXeD 123 !?", "\u0130\u0131 \u03a3\u03c3\u03c2 \u01c5 \uFB01"]:
		rows.append({"t": T(s), "length": s.length(), "hash": s.hash(), "sha256": s.sha256_text(),
			"md5": s.md5_text(), "sha256_buffer": s.sha256_buffer().hex_encode(),
			"utf8": s.to_utf8_buffer().hex_encode(), "upper": T(s.to_upper()), "lower": T(s.to_lower())})
	S["texts"] = rows
	rows = []
	for s: String in ["5", "-5", "12.5", "-12.5", "abc", "", "0.5", "123", "1e5", "+7", "007", ".5", "-.5", "5.",
			"1,5", "\U01F600", "-", "--5", " 5"]:
		for n in [0, 1, 2, 3, 5, -1, -3]:
			rows.append([T(s), n, T(s.pad_zeros(n))])
	S["pad_zeros"] = rows
	rows = []
	for s: String in ["5", "5.1", "5.123456", "-5.5", "abc", "", ".5", "1e5", "5.", "1.2.3", "-0", "0.000"]:
		for n in [0, 1, 2, 3, 6, -1]:
			rows.append([T(s), n, T(s.pad_decimals(n))])
	S["pad_decimals"] = rows
	rows = []
	for c in [["5", 3, "0"], ["abc", 2, " "], ["ab", 5, "*"], ["\U01F600", 3, "-"], ["x", 4, "ab"], ["", 2, " "],
			["abc", -1, " "], ["7", 4, "8"], ["5", 3, ""], ["\U01F600", 2, "\u00e9"]]:
		var s := String(c[0])
		rows.append([T(s), c[1], T(c[2]), T(s.lpad(c[1], c[2])), T(s.rpad(c[1], c[2]))])
	S["lpad_rpad"] = rows
	rows = []
	for s: String in [" a ", "\t\na b\r\n", "  ", "", "\u00a0x\u00a0", "\u3000x\u3000", "\u200bx\u200b",
			String.chr(1) + "x" + String.chr(31), "x" + String.chr(127), "\v\fx\v\f", "\U01F600 "]:
		rows.append([T(s), T(s.strip_edges()), T(s.strip_edges(true, false)), T(s.strip_edges(false, true)),
			T(s.strip_edges(false, false))])
	S["strip_edges"] = rows
	rows = []
	for c in [["a,b,c", ",", true, 0], ["a,,b", ",", true, 0], ["a,,b", ",", false, 0], [",a,", ",", true, 0],
			[",a,", ",", false, 0], ["", ",", true, 0], ["", ",", false, 0], ["abc", "", true, 0],
			["abc", "", false, 0], ["a::b::c", "::", true, 1], ["a::b::c", "::", true, 2], ["a::b::c", "::", true, 5],
			["a b  c", " ", false, 0], ["a b  c", " ", true, 0], ["\U01F600,\U01F600", ",", true, 0],
			["aaa", "aa", true, 0], ["abc", "abc", true, 0], ["abc", "x", true, 0], ["a,b,c", ",", false, 1],
			[",,a", ",", false, 1], ["1:2:3", ":", true, 0], ["\U01F600\U01F600x", "", true, 0], ["a,b,c", ",", true, -1],
			[",a,,b,", ",", false, 1], ["a\U01F600b\U01F600", "\U01F600", true, 0], ["a,b", ",", true, 1],
			["a,b,", ",", false, 2], ["", "", true, 0], ["abc", "", true, 2]]:
		_quiet()
		var parts := []
		for p in String(c[0]).split(c[1], c[2], c[3]):
			parts.append(T(p))
		rows.append([T(c[0]), T(c[1]), c[2], c[3], parts, _take()])
	S["split"] = rows
	var s5 := "a\U01F600b\u00e9c"
	rows = []
	for c in [[0, -1], [1, 1], [1, 2], [3, 10], [5, 1], [6, 1], [0, 0], [2, -1], [4, 1], [-1, 2], [2, -2]]:
		_quiet()
		var out := s5.substr(c[0], c[1])
		rows.append([T(s5), c[0], c[1], T(out), _take()])
	S["substr"] = rows
	rows = []
	for n in [-10, -6, -5, -2, -1, 0, 1, 2, 4, 5, 6, 10]:
		rows.append([T(s5), n, T(s5.left(n)), T(s5.right(n))])
	S["left_right"] = rows
	rows = []
	for b in [[], [0], [255], [1, 2, 3], [0xde, 0xad, 0xbe, 0xef], range(16), [0x0f, 0xf0]]:
		rows.append([b, PackedByteArray(b).hex_encode()])
	S["hex_encode"] = rows
	rows = []
	for h: String in ["", "00", "ff", "FF", "0a1B", "abc", "0g", "zz", "  ", "deadbeef", "DEADBEEF", "0xff", "f",
			"00zz", "0000z0", "00000z", "\u00e9\u00e9", "\U01F600\U01F600", "\U01F600", "a\U01F600"]:
		_quiet()
		var bytes := h.hex_decode()
		rows.append([T(h), Array(bytes), _take()])
	S["hex_decode"] = rows
	rows = []
	for b in [[], [0], [0, 0], [0, 0, 0], [255], [255, 254], [255, 254, 253], [65, 66, 67], [65, 66, 67, 68],
			range(10), [0xfb, 0xff, 0xbf]]:
		_quiet()
		var text := Marshalls.raw_to_base64(PackedByteArray(b))
		rows.append([b, text, _take()])
	S["base64_encode"] = rows
	rows = []
	for t: String in ["", "AA==", "AAA=", "AAAA", "AA=", "AA", "A", "QUJD", "QUJD\n", " QUJD", "QUJD====", "QU JD",
			"@@@@", "QUJDRA", "QUJDRA==", "+/8=", "-_8=", "QUJD=QUJD", "QUJDRA=", "////", "QUJD\r\n", "QUJD\nQUJD",
			"QU\nJD", "QUJD\n\n", "\nQUJD", "QUJD ", "QUJD\t", "Q===", "QQ==\n", "QQ=\n=", "QUJD\r", "QUJDRA==\r\n",
			"====", "A===", "AB==", "ABC=", "AB=C", "QUJ\nD", "QUJD\n ", "QUJD\r\nQUJD\r\n", "=", "==", "QUJDRA=\n=",
			"QUJD\u00e9", "QU\u00e9JD", "QUJDQUJD", "AA\n\n\n\n\n\n", "AAA\n\n\n\n\n\n\n\n", "AAAAA", "AA=\n\n\n\n\n",
			"QUJD \n", "QUJD\r\r\n"]:
		_quiet()
		var bytes := Marshalls.base64_to_raw(t)
		rows.append([T(t), Array(bytes), _take()])
	S["base64_decode"] = rows
	rows = []
	for b in [[0x41], [0xc3, 0xa9], [0xf0, 0x9f, 0x98, 0x80], [0xc0, 0x80], [0x80], [0x41, 0x80, 0x42],
			[0xe2, 0x82], [0xed, 0xa0, 0x80], [0xf4, 0x90, 0x80, 0x80], [0xef, 0xbb, 0xbf, 0x41], [0x41, 0x00, 0x42],
			[0xff], [0xfe, 0xff], [0xe2, 0x82, 0xac], [0xc3], [], [0xf8, 0x88, 0x80, 0x80, 0x80],
			[0xfc, 0x84, 0x80, 0x80, 0x80, 0x80], [0xe0, 0x80, 0x80], [0xf0, 0x80, 0x80, 0x80], [0xc1, 0xbf],
			[0xe2, 0x41, 0x42], [0xf0, 0x9f, 0x98], [0xf0, 0x9f, 0x98, 0x41], [0xef, 0xbb, 0xbf],
			[0xef, 0xbb, 0xbf, 0xef, 0xbb, 0xbf, 0x41], [0x41, 0xef, 0xbb, 0xbf], [0xc2, 0x80], [0xef, 0xbf, 0xbf],
			[0xed, 0x9f, 0xbf], [0xee, 0x80, 0x80], [0xf4, 0x8f, 0xbf, 0xbf], [0x0d, 0x0a], [0xe2, 0x00, 0x41],
			[0xe0, 0xa0], [0xf0, 0x90, 0x80], [0xf5, 0x80, 0x80, 0x80], [0xc0, 0xaf], [0xe0, 0x9f, 0xbf],
			[0xf0, 0x8f, 0xbf, 0xbf], [0x80, 0x80, 0x41], [0xed, 0xbf, 0xbf], [0xef, 0xbb], [0xef, 0xbb, 0x41],
			[0xc3, 0xa9, 0xc3], [0xf0, 0x9f, 0x98, 0x80, 0x80], [0xe2, 0x82, 0xe2, 0x82, 0xac], [0xc2, 0xc2, 0xa9],
			[0xe0, 0x80, 0xaf], [0xe0, 0x80, 0x41], [0xed, 0xa0, 0x41], [0xf4, 0x90, 0x41], [0xf8, 0x80, 0x41],
			[0xc0, 0x41], [0xef, 0xbb, 0xbf, 0x00]]:
		_quiet()
		var s := PackedByteArray(b).get_string_from_utf8()
		rows.append([b, T(s), _take()])
	S["utf8_decode"] = rows
	rows = []
	for s: String in ["hello world", "helloWorld", "hello_world", "HELLO", "kill_feed", "hud_scale", "x", "",
			"  two  spaces ", "ABCDef", "snake_case_name", "camelCaseName2D", "already Capitalized", "\u00e9t\u00e9",
			"left_stick", "fire", "AIM_ASSIST", "v2Value", "a1b2"]:
		rows.append([T(s), T(s.capitalize())])
	S["capitalize"] = rows
	rows = []
	for s: String in ["a\"b", "a\\b", "tab\t", "nl\n", "cr\r", "\u00e9", "\U01F600", "'", "?", String.chr(1),
			String.chr(127), "\a\b\f\v", "/"]:
		rows.append([T(s), T(s.c_escape()), T(s.json_escape())])
	S["c_escape_json_escape"] = rows
	rows = []
	for s: String in ["abc", "a b", "a+b", "a/b?c=d&e", "\u00e9", "\U01F600", "~-._", "%41", "100%", "A-Z_a-z.0~9",
			"\t\n", "*'()!", "[]{}", "\u00a0", " ", "#", ";,", "\u07ff\u0800", ""]:
		rows.append([T(s), T(s.uri_encode())])
	S["uri_encode"] = rows
	rows = []
	for s: String in ["a%20b", "a+b", "%C3%A9", "%c3%a9", "%zz", "%", "%E2%82", "%F0%9F%98%80", "abc"]:
		_quiet()
		var out := s.uri_decode()
		rows.append([T(s), T(out), _take()])
	S["uri_decode"] = rows
	rows = []
	for cp in [65, 233, 0x1F600, 0x10FFFF, 0xFFFD, 32, 0xD800, 0xDFFF, 0x110000, 0, 0x7FFFFFFF, -1, 1, 0xFFFF]:
		var s := String.chr(cp)
		rows.append([cp, T(s), s.length(), s.unicode_at(0)])
	S["chr"] = rows
	rows = []
	for i in [-1, 0, 1, 2, 3, 5, 100]:
		_quiet()
		var u := s5.unicode_at(i)
		rows.append([T(s5), i, u, _take()])
	S["unicode_at"] = rows
	# Seeded byte strings for get_string_from_utf8 (lead bytes, continuation bytes, ASCII, NUL, BOM) and texts for
	# base64_to_raw (digits, padding, line breaks, spaces, characters base64 does not have).
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261205
	rows = []
	var leads := [0xc0, 0xc1, 0xc2, 0xc3, 0xdf, 0xe0, 0xe1, 0xe2, 0xed, 0xee, 0xef, 0xf0, 0xf1, 0xf4, 0xf5, 0xf7,
		0xf8, 0xfb, 0xfc, 0xfd, 0xfe, 0xff]
	for n in 1500:
		var b := PackedByteArray()
		if rng.randi_range(0, 9) == 0:
			b.append_array(PackedByteArray([0xef, 0xbb, 0xbf]))
		for k in rng.randi_range(1, 9):
			var r := rng.randi_range(0, 99)
			if r < 40:
				b.append(rng.randi_range(0x80, 0xbf))
			elif r < 75:
				b.append(leads[rng.randi_range(0, leads.size() - 1)])
			elif r < 97:
				b.append(rng.randi_range(0x20, 0x7f))
			else:
				b.append(0)
		_quiet()
		var s := b.get_string_from_utf8()
		rows.append([Array(b), T(s), _take()])
	S["utf8_fuzz"] = rows
	rows = []
	var digits := "ABCQRSTdgw019+/"
	var others := ["=", "=", "\n", "\r", " ", "\t", "-", "_", "\u00e9", "\U01F600", "@"]
	for n in 1500:
		var t := ""
		for k in rng.randi_range(0, 14):
			if rng.randi_range(0, 99) < 62:
				t += digits[rng.randi_range(0, digits.length() - 1)]
			else:
				t += others[rng.randi_range(0, others.size() - 1)]
		_quiet()
		var bytes := Marshalls.base64_to_raw(t)
		rows.append([T(t), Array(bytes), _take()])
	S["base64_fuzz"] = rows
	_write("string.json", {"about": "String functions. texts: length() (code points), hash(), sha256_text(), " +
		"md5_text(), sha256_buffer() and to_utf8_buffer() as hex, to_upper(), to_lower(). pad_zeros / " +
		"pad_decimals: [text, n, out]. lpad_rpad: [text, n, pad, lpad, rpad]. strip_edges: [text, both, left " +
		"only, right only, neither]. split: [text, delimiter, allow_empty, maxsplit, parts, log]. substr: [text, " +
		"from, len, out, log]. left_right: [text, n, left(n), right(n)]. hex_encode: [bytes, text]. hex_decode / " +
		"base64_decode: [text, bytes, log]. base64_encode: [bytes, text, log]. utf8_decode: [bytes, text, log]. " +
		"capitalize: [text, out]. c_escape_json_escape: [text, c_escape(), json_escape()]. uri_encode / " +
		"uri_decode: [text, out(, log)]. chr: [code point, String.chr(cp), length, unicode_at(0)]. unicode_at: " +
		"[text, index, unicode_at(index), log]. utf8_fuzz: [bytes, get_string_from_utf8(), log] for seeded random " +
		"bytes. base64_fuzz: [text, Marshalls.base64_to_raw(text), log] for seeded random texts."}, S)


# --- case_table.json: String.to_upper / to_lower for every code point ------------------------------------------

func _make_case_table() -> void:
	var upper := []
	var lower := []
	for cp in range(1, 0x110000):
		if cp >= 0xD800 and cp <= 0xDFFF:
			continue
		var s := String.chr(cp)
		var u := s.to_upper()
		if u != s:
			upper.append([cp, u.unicode_at(0)] if u.length() == 1 else [cp, T(u)])
		var l := s.to_lower()
		if l != s:
			lower.append([cp, l.unicode_at(0)] if l.length() == 1 else [cp, T(l)])
	_write("case_table.json", {"about": "String.to_upper() and to_lower() of every code point 1..0x10FFFF " +
		"(surrogates left out): [code point, the code point it becomes] for every one that changes; every other " +
		"code point stays as it is. Godot maps one code point to one (no special casing: no SS for sharp s)."},
		{"upper": upper, "lower": lower})


# --- format.json: the % operator ------------------------------------------------------------------------------

func _make_format() -> void:
	var rows := []
	for c in FORMATS:
		_quiet()
		var out: Variant = _fmt(c[0], c[1])
		var row := {"fmt": T(c[0]), "args": V(c[1]), "out": T(out) if out != null else null, "log": _take()}
		row["typed_out"] = T(_fmt_typed(c[0], c[1]))
		row["typed_log"] = _take()
		rows.append(row)
	var single := []
	for c in FORMATS_SINGLE:
		_quiet()
		var out: Variant = _fmt(c[0], c[1])
		var row := {"fmt": T(c[0]), "arg": V(c[1]), "out": T(out) if out != null else null, "log": _take()}
		row["typed_out"] = T(_fmt_typed_single(c[0], c[1]))
		row["typed_log"] = _take()
		single.append(row)
	var vector := []
	for c in FORMATS_VECTOR:
		_quiet()
		var out: Variant = _fmt(c[0], c[1])
		var out_log := _take()
		var typed := _fmt_typed(c[0], c[1])
		var typed_log := _take()
		var args := []
		for a in c[1]:
			if a is Vector2:
				args.append(["v2", FV2(a)])
			elif a is Vector3:
				args.append(["v3", FV3(a)])
			else:
				args.append(V(a))
		vector.append({"fmt": T(c[0]), "args": args, "out": T(out) if out != null else null, "log": out_log,
			"typed_out": T(typed), "typed_log": typed_log})
	_write("format.json", {"about": "GDScript's `format % [arguments]` (String.sprintf). typed_out / typed_log: " +
		"the typed % (a String format and an Array or a value of a known type, as the game's \"text %d\" % [x] " +
		"is), the same in the editor, a debug and a release build: the text, or at an error the format " +
		"unchanged with \"String formatting error: <error>.\" in the log (the script goes on). out / log: the % " +
		"with an untyped (Variant) operand in the editor or a debug build: the text, or null when Godot stopped " +
		"the script function at an error (its text in log); a release build does not stop there, and what it " +
		"gives depends on what that % ran before (not pinned). single: `format % value` with a value that is " +
		"not an Array. vector: %v, where an argument is a value or [\"v2\", [x, y]] / [\"v3\", [x, y, z]] " +
		"(a Vector2 / Vector3, its float32 components as float bits)."},
		{"cases": rows, "single": single, "vector": vector})


# --- math.json --------------------------------------------------------------------------------------------------

func _make_math() -> void:
	var S := {}
	var g1: Array = [0.0, -0.0, 0.5, -0.5, 1.5, -1.5, 2.5, -2.5, fb("3fdfffffffffffff"), fb("bfdfffffffffffff"), 1.0,
		-1.0, fb("3ff7ffffffffffff"), fb("432fffffffffffff"), fb("c32fffffffffffff"), fb("4330000000000001"), 0.1,
		0.7, 3.7, -3.7, 1e15 + 0.3, fb("7e37e43c8800759c"), fb("fe37e43c8800759c"), fb("0000000000000001"),
		fb("8000000000000001"), INF, -INF, NAN, _two63, -_two63, fb("43dfffffffffffff"), fb("c3dfffffffffffff"),
		123.456, -0.0001]
	for fn in ["roundf", "floorf", "ceilf", "absf", "signf"]:
		var rows := []
		for x: float in g1:
			var r: float
			match fn:
				"roundf":
					r = roundf(x)
				"floorf":
					r = floorf(x)
				"ceilf":
					r = ceilf(x)
				"absf":
					r = absf(x)
				"signf":
					r = signf(x)
			rows.append([F(x), F(r)])
		S[fn] = rows
	for fn in ["roundi", "floori", "ceili"]:
		var rows := []
		var x86 := []
		for x: float in g1:
			var r: int
			match fn:
				"roundi":
					r = roundi(x)
				"floori":
					r = floori(x)
				"ceili":
					r = ceili(x)
			if _fits_i64(x):
				rows.append([F(x), str(r)])
			else:
				x86.append([F(x), str(r)])
		S[fn] = rows
		S[fn + "_x86"] = x86
	var rows := []
	for x: int in [-5, 0, 7, -9223372036854775807 - 1, 9223372036854775807]:
		rows.append([str(x), str(signi(x))])
	S["signi"] = rows
	rows = []
	for x: float in [0.0, 1.0, 45.0, 90.0, 180.0, 360.0, -45.0, 57.29577951308232, PI, TAU, 1e10, 0.1]:
		rows.append([F(x), F(deg_to_rad(x)), F(rad_to_deg(x))])
	S["deg_rad"] = rows
	rows = []
	# (10.005 and 10.555, as bits: the server lane's cases; snappedf(10.555, 0.01) is 10.56)
	for x: float in [0.0, 0.05, 0.15, 0.25, 0.35, 1.25, 2.5, -2.5, -0.15, 7.0, 7.5, -7.5, 1234.5678, 0.1 + 0.2, 1e-9,
			0.123456, -0.0, fb("4024028f5c28f5c3"), fb("40251c28f5c28f5c")]:
		for st: float in [0.0, 0.1, 0.25, 0.5, 1.0, 2.0, 5.0, 0.01, 0.001, -1.0, 0.3]:
			rows.append([F(x), F(st), F(snappedf(x, st))])
	S["snappedf"] = rows
	rows = []
	for x: float in [-7.5, -2.5, 0.0, 2.5, 3.4, 7.5, 12.6]:
		for st: int in [0, 1, 2, 5, -2]:
			rows.append([F(x), str(st), str(snappedi(x, st))])
	S["snappedi"] = rows
	rows = []
	for a: float in [-7.5, -7.0, -0.5, -0.0, 0.0, 0.5, 7.0, 7.5, 361.0, -361.0, 1e-10, TAU, 1e17, 3.0]:
		for b: float in [3.0, -3.0, 0.5, 360.0, TAU, 0.001, 0.0, INF, 0.1]:
			rows.append([F(a), F(b), F(fmod(a, b)), F(fposmod(a, b))])
	S["fmod_fposmod"] = rows
	rows = []
	for a: int in [-7, -6, -1, 0, 1, 6, 7, 9223372036854775807, -9223372036854775807 - 1]:
		for b: int in [3, -3, 1, 2, 7]:
			rows.append([str(a), str(b), str(posmod(a, b))])
	S["posmod"] = rows
	# A variable, not the literal 0: GDScript works out posmod(5, 0) while it compiles the script, and that
	# error is printed before the Logger listens.
	var zero := 0
	_quiet()
	var pm0 := posmod(5, zero)
	S["posmod_zero"] = [["5", "0", str(pm0), _take()]]
	rows = []
	for x: int in [0, 5, -5, 9223372036854775807, -9223372036854775807, -9223372036854775807 - 1]:
		rows.append([str(x), str(absi(x))])
	S["absi"] = rows
	rows = []
	for x: float in [0.0, 1.0, 0.5, 2.0, 0.001, 10.0, 0.3, 1e-10, -1.0, INF]:
		rows.append([F(x), F(linear_to_db(x)), F(db_to_linear(x))])
	S["db"] = rows
	rows = []
	# (the last ones land within CMP_EPSILON of max after the wrap, which wrapf turns into min)
	for v: float in [-1.5, -1.0, -0.5, -0.0, 0.0, 0.5, 1.0, 1.5, 3.2, 359.9, 360.0, 360.1, 7.0, -7.25, 4.0,
			359.9999999, -1e-7, 0.999999999, 6.283185, -3.1415926]:
		for r in [[0.0, 1.0], [-PI, PI], [0.0, 360.0], [-180.0, 180.0], [1.0, 1.0], [2.0, 1.0], [0.0, TAU],
				[-1.0, 0.0], [0.0, 1e-6]]:
			rows.append([F(v), F(r[0]), F(r[1]), F(wrapf(v, r[0], r[1]))])
	S["wrapf"] = rows
	rows = []
	for v: int in [-7, -6, -5, -1, 0, 1, 4, 5, 6, 11, 12]:
		for r in [[0, 5], [-3, 3], [1, 1], [5, 0], [0, 1], [-10, -5]]:
			rows.append([str(v), str(r[0]), str(r[1]), str(wrapi(v, r[0], r[1]))])
	S["wrapi"] = rows
	rows = []
	for v: float in [-1.0, -0.0, 0.0, 0.5, 1.0, 2.0, NAN, INF, -INF]:
		for r in [[0.0, 1.0], [1.0, 0.0], [-INF, INF], [0.5, 0.5]]:
			rows.append([F(v), F(r[0]), F(r[1]), F(clampf(v, r[0], r[1]))])
	S["clampf"] = rows
	rows = []
	for v: int in [-5, 0, 3, 10, 9223372036854775807]:
		for r in [[0, 5], [5, 0], [3, 3]]:
			rows.append([str(v), str(r[0]), str(r[1]), str(clampi(v, r[0], r[1]))])
	S["clampi"] = rows
	rows = []
	for p in [[1.0, 2.0], [2.0, 1.0], [NAN, 1.0], [1.0, NAN], [-0.0, 0.0], [0.0, -0.0], [INF, -INF]]:
		rows.append([F(p[0]), F(p[1]), F(maxf(p[0], p[1])), F(minf(p[0], p[1]))])
	S["maxf_minf"] = rows
	rows = []
	for p in [[1, 2], [-5, 3], [9223372036854775807, -1]]:
		rows.append([str(p[0]), str(p[1]), str(maxi(p[0], p[1])), str(mini(p[0], p[1]))])
	S["maxi_mini"] = rows
	rows = []
	for ab in [[0.0, 10.0], [10.0, 0.0], [-5.0, 5.0], [1.0, 1.0], [0.1, 0.2]]:
		for t: float in [0.0, 0.25, 0.5, 1.0, 1.5, -0.5, 0.1]:
			rows.append([F(ab[0]), F(ab[1]), F(t), F(lerpf(ab[0], ab[1], t))])
	S["lerpf"] = rows
	rows = []
	for c in [[0.0, 10.0, 5.0], [10.0, 0.0, 5.0], [0.0, 10.0, 15.0], [5.0, 5.0, 5.0], [5.0, 5.0, 6.0],
			[-1.0, 1.0, 0.0], [0.1, 0.3, 0.2]]:
		rows.append([F(c[0]), F(c[1]), F(c[2]), F(inverse_lerp(c[0], c[1], c[2]))])
	S["inverse_lerp"] = rows
	rows = []
	for c in [[5.0, 0.0, 10.0, 0.0, 100.0], [15.0, 0.0, 10.0, 0.0, 100.0], [0.5, 0.0, 1.0, 10.0, 20.0],
			[1.0, 1.0, 1.0, 0.0, 1.0], [-2.0, -4.0, 0.0, 100.0, 0.0]]:
		rows.append([F(c[0]), F(c[1]), F(c[2]), F(c[3]), F(c[4]), F(remap(c[0], c[1], c[2], c[3], c[4]))])
	S["remap"] = rows
	var froms := [0.0, PI, -PI, 3.0, -3.0, 6.0, 10.0, 0.5]
	var tos := [0.0, 0.1, PI / 2, -PI / 2, PI, -PI, TAU, 3 * PI, -3.0, 0.5]
	rows = []
	for a: float in froms:
		for b: float in tos:
			for t: float in [0.0, 0.25, 0.5, 1.0, 0.1]:
				rows.append([F(a), F(b), F(t), F(lerp_angle(a, b, t))])
	S["lerp_angle"] = rows
	rows = []
	for a: float in froms:
		for b: float in tos:
			rows.append([F(a), F(b), F(angle_difference(a, b))])
	S["angle_difference"] = rows
	rows = []
	for a: float in [0.0, 1.0, -1.0, 5.5, 0.1]:
		for b: float in [0.0, 1.0, -1.0, 10.0, 5.5]:
			for d: float in [0.0, 0.5, 1.0, 10.0, -1.0, 0.05]:
				rows.append([F(a), F(b), F(d), F(move_toward(a, b, d))])
	S["move_toward"] = rows
	rows = []
	for ft in [[0.0, 1.0], [1.0, 0.0], [0.0, 0.0], [-2.0, 2.0], [5.0, 5.0], [0.1, 0.2], [1e-6, 2e-6], [2e-6, 1e-6],
			[5.000001, 5.0]]:
		for x: float in [-1.0, 0.0, 0.1, 0.25, 0.5, 0.75, 1.0, 2.0, 5.0, 0.15, 1.5e-6]:
			rows.append([F(ft[0]), F(ft[1]), F(x), F(smoothstep(ft[0], ft[1], x))])
	S["smoothstep"] = rows
	rows = []
	for x: float in [-0.5, 0.0, 0.1, 0.25, 0.5, 0.75, 0.9, 1.0, 1.5]:
		for c: float in [-3.0, -2.0, -1.0, -0.5, 0.0, 0.2, 0.5, 1.0, 2.0, 3.0, 4.8]:
			rows.append([F(x), F(c), F(ease(x, c))])
	S["ease"] = rows
	rows = []
	for p in [[1.0, 1.00001], [1.0, 1.000009], [1.0, 1.0000100001], [0.0, 0.00001], [0.0, 0.000009],
			[100000.0, 100000.5], [100000.0, 100001.0], [INF, INF], [-INF, INF], [NAN, NAN], [1e-10, 2e-10],
			[-1.0, -1.000005], [fb("40f869ffd70a3d71"), 100000.0], [100000.0, fb("40f869ffd70a3d71")],
			[99999.0, 100000.0], [fb("40f869ffd70a3d71"), 99999.0]]:
		rows.append([F(p[0]), F(p[1]), is_equal_approx(p[0], p[1])])
	S["is_equal_approx"] = rows
	rows = []
	for x: float in [0.0, 1e-5, 9.99e-6, -1e-6, NAN, -0.0, 1e-4, INF]:
		rows.append([F(x), is_zero_approx(x)])
	S["is_zero_approx"] = rows
	rows = []
	for p in [[7, 2], [-7, 2], [7, -2], [-7, -2], [9223372036854775807, 2], [0, 5], [-9223372036854775807 - 1, 3]]:
		var a: int = p[0]
		var b: int = p[1]
		rows.append([str(a), str(b), str(a / b), str(a % b), str(a + b), str(a - b), str(a * b)])
	S["int_ops"] = rows
	S["nan_bits"] = _nan_bits()
	_write("math.json", {"about": "Godot's maths functions (@GlobalScope), one section per function, each row " +
		"[inputs..., output] (floats as bits, ints as int64 text, bools as JSON). fmod_fposmod: [a, b, fmod, " +
		"fposmod]. deg_rad: [x, deg_to_rad(x), rad_to_deg(x)]. db: [x, linear_to_db(x), db_to_linear(x)]. " +
		"maxf_minf / maxi_mini: [a, b, max, min]. posmod_zero: [a, b, posmod, log]. <fn>_x86: roundi / floori / " +
		"ceili of NaN, infinities and values outside int64 (C++ undefined; the x86-64 answer). int_ops: [a, b, " +
		"a / b, a % b, a + b, a - b, a * b] in GDScript int (wrapping). nan_bits: [function, [arguments], " +
		"result, \"%f\" % result] where a NaN goes in or comes out, every NaN as its bits: a NaN argument is " +
		"GDScript's NAN (7ff8000000000000) and comes out as it went in; fff8000000000000 is the NaN this " +
		"machine's processor makes for an invalid operation (0 / 0, INF - INF, fmod(1, 0)), which an ARM " +
		"processor makes as 7ff8000000000000. sub, div and mul are GDScript's - / *."}, S)


## The nan_bits rows. The arguments are variables, never literals: GDScript works out a call on constants while
## it compiles the script, and its constant pool keeps one NaN for every NaN constant (so fmod(1.0, 0.0) written
## with literals gives 7ff8, where the same call at run time gives the processor's NaN).
func _nan_bits() -> Array:
	var nan: float = NAN
	var inf: float = INF
	var z := 0.0
	var one := 1.0
	var two := 2.0
	var half := 0.5
	var rows := []
	for c in [["linear_to_db", [-two]], ["linear_to_db", [-inf]], ["linear_to_db", [nan]], ["linear_to_db", [z]],
			["db_to_linear", [nan]], ["fmod", [one, z]], ["fmod", [-one, z]], ["fmod", [z, z]], ["fmod", [inf, one]],
			["fmod", [-inf, one]], ["fmod", [nan, one]], ["fmod", [one, nan]], ["fmod", [nan, z]], ["fmod", [-z, nan]],
			["fmod", [one, inf]], ["fposmod", [one, z]], ["fposmod", [-one, z]], ["fposmod", [inf, one]],
			["fposmod", [nan, one]], ["fposmod", [one, nan]], ["fposmod", [-one, inf]],
			["angle_difference", [nan, one]], ["angle_difference", [one, nan]], ["angle_difference", [inf, z]],
			["angle_difference", [z, inf]], ["lerp_angle", [nan, one, half]], ["lerp_angle", [z, one, nan]],
			["lerp_angle", [inf, z, half]], ["move_toward", [z, one, nan]], ["move_toward", [nan, one, one]],
			["move_toward", [z, nan, one]], ["move_toward", [one, one, nan]], ["move_toward", [inf, inf, one]],
			["move_toward", [z, inf, inf]], ["wrapf", [nan, z, one]], ["wrapf", [inf, z, one]], ["wrapf", [one, z, nan]],
			["wrapf", [one, z, inf]], ["snappedf", [nan, one]], ["snappedf", [one, nan]], ["snappedf", [inf, one]],
			["snappedf", [one, inf]], ["snappedf", [nan, z]], ["lerpf", [nan, one, half]], ["lerpf", [z, one, nan]],
			["lerpf", [inf, -inf, half]], ["lerpf", [z, inf, z]], ["inverse_lerp", [z, z, z]],
			["inverse_lerp", [one, one, one]], ["inverse_lerp", [nan, one, z]], ["remap", [z, z, z, one, two]],
			["remap", [nan, z, one, z, one]], ["smoothstep", [z, one, nan]], ["smoothstep", [nan, one, half]],
			["smoothstep", [z, nan, half]], ["ease", [nan, two]], ["ease", [nan, half]], ["ease", [nan, -two]],
			["ease", [half, nan]], ["deg_to_rad", [nan]], ["rad_to_deg", [nan]], ["maxf", [one, nan]],
			["maxf", [nan, one]], ["minf", [one, nan]], ["clampf", [nan, z, one]], ["absf", [nan]], ["roundf", [nan]],
			["floorf", [nan]], ["ceilf", [nan]], ["signf", [nan]], ["sub", [inf, inf]], ["div", [z, z]],
			["mul", [z, inf]], ["sub", [nan, one]], ["mul", [-one, nan]]]:
		var r := _nan_call(c[0], c[1])
		rows.append([c[0], FL(c[1]), F(r), T(_fmt("%f", [r]))])
	return rows


func _nan_call(fn: String, a: Array) -> float:
	match fn:
		"linear_to_db":
			return linear_to_db(a[0])
		"db_to_linear":
			return db_to_linear(a[0])
		"fmod":
			return fmod(a[0], a[1])
		"fposmod":
			return fposmod(a[0], a[1])
		"angle_difference":
			return angle_difference(a[0], a[1])
		"lerp_angle":
			return lerp_angle(a[0], a[1], a[2])
		"move_toward":
			return move_toward(a[0], a[1], a[2])
		"wrapf":
			return wrapf(a[0], a[1], a[2])
		"snappedf":
			return snappedf(a[0], a[1])
		"lerpf":
			return lerpf(a[0], a[1], a[2])
		"inverse_lerp":
			return inverse_lerp(a[0], a[1], a[2])
		"remap":
			return remap(a[0], a[1], a[2], a[3], a[4])
		"smoothstep":
			return smoothstep(a[0], a[1], a[2])
		"ease":
			return ease(a[0], a[1])
		"deg_to_rad":
			return deg_to_rad(a[0])
		"rad_to_deg":
			return rad_to_deg(a[0])
		"maxf":
			return maxf(a[0], a[1])
		"minf":
			return minf(a[0], a[1])
		"clampf":
			return clampf(a[0], a[1], a[2])
		"absf":
			return absf(a[0])
		"roundf":
			return roundf(a[0])
		"floorf":
			return floorf(a[0])
		"ceilf":
			return ceilf(a[0])
		"signf":
			return signf(a[0])
		"sub":
			return a[0] - a[1]
		"div":
			return a[0] / a[1]
		"mul":
			return a[0] * a[1]
	_fail("nan_bits: no function " + fn)
	return 0.0


# --- rng.json: RandomNumberGenerator (PCG32) and the global generator --------------------------------------------

func _rng_args(args: Array) -> Array:
	var out := []
	for a in args:
		out.append(FL(a) if typeof(a) == TYPE_ARRAY else N(a))
	return out


func _rng_call(rng: RandomNumberGenerator, call: String, args: Array) -> Variant:
	match call:
		"randi":
			return rng.randi()
		"randf":
			return rng.randf()
		"randf_range":
			return rng.randf_range(args[0], args[1])
		"randi_range":
			return rng.randi_range(args[0], args[1])
		"randfn":
			return rng.randfn(args[0], args[1])
		"rand_weighted":
			return rng.rand_weighted(PackedFloat32Array(args[0]))
	return null


func _global_call(call: String, args: Array) -> Variant:
	match call:
		"randi":
			return randi()
		"randf":
			return randf()
		"randf_range":
			return randf_range(args[0], args[1])
		"randi_range":
			return randi_range(args[0], args[1])
		"randfn":
			return randfn(args[0], args[1])
	return null


func _make_rng() -> void:
	var S := {}
	var rows := []
	for s: int in SEEDS:
		for c in RNG_CALLS:
			var rng := RandomNumberGenerator.new()
			rng.seed = s
			var row := {"seed": str(s), "state_after_seed": str(rng.state), "call": c[0], "args": _rng_args(c[1])}
			var vals := []
			for i in 50:
				vals.append(N(_rng_call(rng, c[0], c[1])))
			row["values"] = vals
			row["state_after"] = str(rng.state)
			row["seed_after"] = str(rng.seed)
			rows.append(row)
	S["sequences"] = rows
	rows = []
	for s: int in SEEDS:
		var rng := RandomNumberGenerator.new()
		rng.seed = s
		var calls := []
		for round_i in 3:
			for c in RNG_CYCLE:
				var v: Variant = _rng_call(rng, c[0], c[1])
				calls.append([c[0], _rng_args(c[1]), N(v), str(rng.state)])
		rows.append({"seed": str(s), "calls": calls})
	S["mixed"] = rows
	rows = []
	for st: int in [0, 1, 123456789, -1, 6364136223846793005, 1442695040888963407]:
		var rng := RandomNumberGenerator.new()
		rng.seed = 12345
		rng.state = st
		var row := {"seed": "12345", "state": str(st), "state_back": str(rng.state)}
		var vals := []
		for i in 5:
			vals.append(rng.randi())
		for i in 2:
			vals.append(F(rng.randf()))
		row["values"] = vals
		row["state_after"] = str(rng.state)
		row["seed_after"] = str(rng.seed)
		rows.append(row)
	S["set_state"] = rows
	# States whose next draw is 0 (state 0) or 0xFFFFFFFF (bits 41..58 set): the rare branches (randf of a
	# first draw of 0, randi_range over the whole int32 range). [state, call, args, value, state after].
	rows = []
	for st: int in [0, 0x07FFFE0000000000]:
		for c in [["randi", []], ["randf", []], ["randf_range", [-8.0, 8.0]], ["randi_range", [-2147483648, 2147483647]],
				["randi_range", [0, 9]], ["randfn", [0.0, 1.0]], ["rand_weighted", [[1.0, 2.0, 3.0]]]]:
			var rng := RandomNumberGenerator.new()
			rng.seed = 12345
			rng.state = st
			var v: Variant = _rng_call(rng, c[0], c[1])
			rows.append([str(st), c[0], _rng_args(c[1]), N(v), str(rng.state)])
	S["crafted_states"] = rows
	rows = []
	for s: int in [0, 1, 12345, -9223372036854775807 - 1]:
		for c in [["randi", []], ["randf", []], ["randf_range", [-8.0, 8.0]], ["randf_range", [0.8, 1.25]],
				["randi_range", [0, 9]], ["randi_range", [-5, 5]], ["randfn", [0.0, 1.0]], ["randfn", [10.0, 2.0]]]:
			seed(s)
			var vals := []
			for i in 10:
				vals.append(N(_global_call(c[0], c[1])))
			rows.append({"seed": str(s), "call": c[0], "args": _rng_args(c[1]), "values": vals, "next_randi": randi()})
	S["global"] = rows
	rows = []
	for s: int in SEEDS:
		var r := rand_from_seed(s)
		rows.append([str(s), str(r[0]), str(r[1])])
	S["rand_from_seed"] = rows
	rows = []
	for s: int in [0, 1, 12345]:
		for n in [0, 1, 2, 3, 5, 10, 52]:
			seed(s)
			var a := range(n)
			a.shuffle()
			rows.append({"seed": str(s), "items": range(n), "result": a, "next_randi": randi()})
		seed(s)
		var names := ["ANNA", "BEN", "CARL", "DORA", "EVE", "FINN"]
		names.shuffle()
		rows.append({"seed": str(s), "items": ["ANNA", "BEN", "CARL", "DORA", "EVE", "FINN"], "result": names,
			"next_randi": randi()})
	S["shuffle"] = rows
	rows = []
	for s: int in [0, 1, 12345]:
		seed(s)
		var picks := []
		for i in 20:
			picks.append([10, 20, 30, 40, 50, 60, 70].pick_random())
		rows.append({"seed": str(s), "items": [10, 20, 30, 40, 50, 60, 70], "picks": picks, "next_randi": randi()})
	var empty := []
	seed(0)
	_quiet()
	var none: Variant = empty.pick_random()
	rows.append({"seed": "0", "items": [], "picks": [none], "log": _take(), "next_randi": randi()})
	S["pick_random"] = rows
	rows = []
	for p in [[5000000000, 5000000001], [-3000000000, 3000000000], [0, 4294967300], [2147483647, -2147483648],
			[2147483648, 2147483650], [-2147483649, -2147483648], [-9223372036854775807 - 1, 9223372036854775807]]:
		var rng := RandomNumberGenerator.new()
		rng.seed = 0
		var vals := []
		for i in 6:
			vals.append(rng.randi_range(p[0], p[1]))
		seed(0)
		var gvals := []
		for i in 6:
			gvals.append(randi_range(p[0], p[1]))
		rows.append({"from": str(p[0]), "to": str(p[1]), "values": vals, "global_values": gvals,
			"state_after": str(rng.state)})
	S["randi_range_wide"] = rows
	rows = []
	for w in [[], [0.0, 0.0], [-1.0, 2.0], [2.0, -0.5, 1.0], [NAN, 1.0], [INF, 1.0], [1.0, INF], [0.0, 0.0, 0.0, 3.0],
			[1e30, 1e30, 1.0]]:
		var rng := RandomNumberGenerator.new()
		rng.seed = 42
		_quiet()
		var vals := []
		for i in 3:
			vals.append(rng.rand_weighted(PackedFloat32Array(w)))
		rows.append({"weights": FL(w), "values": vals, "log": _take(), "state_after": str(rng.state)})
	S["rand_weighted_edge"] = rows
	_write("rng.json", {"about": "RandomNumberGenerator (PCG32). sequences: rng.seed = seed, then 50 calls of " +
		"one kind (args as given: floats as bits; Godot narrows float arguments to float32), the state and seed " +
		"after. mixed: one generator through 3 rounds of mixed calls, [call, args, value, state after]. " +
		"set_state: rng.seed = 12345 then rng.state = state. global: seed(s) then 10 calls of the global " +
		"functions, next_randi = the global randi() after them. rand_from_seed: [seed, value, next seed]. " +
		"shuffle / pick_random: seed(s) then Array.shuffle() / pick_random() on items (the last pick_random row: " +
		"an empty array, its log). randi_range_wide: rng.seed = 0 then 6 rng.randi_range(from, to), and seed(0) " +
		"then 6 global randi_range(from, to), with ints past int32 (Godot takes their low 32 bits). " +
		"rand_weighted_edge: rng.seed = 42 then 3 rand_weighted(weights), the log and the state after. " +
		"crafted_states: rng.state = a state whose next draw is 0 or 0xFFFFFFFF, then one call: [state, call, " +
		"args, value, state after]. States " +
		"and seeds are uint64 bit patterns written as int64; randi values are uint32."}, S)


# --- vector.json ------------------------------------------------------------------------------------------------

func _make_vector() -> void:
	var S := {}
	var rows := []
	for p in V2S:
		var v := Vector2(p[0], p[1])
		var rot := []
		for a: float in ANGLES:
			rot.append(FV2(v.rotated(a)))
		rows.append({"v": FV2(v), "length": F(v.length()), "length_squared": F(v.length_squared()),
			"normalized": FV2(v.normalized()), "angle": F(v.angle()), "is_normalized": v.is_normalized(),
			"rotated": rot})
	S["vector2"] = rows
	rows = []
	for p in V2S:
		for q in V2W:
			var v := Vector2(p[0], p[1])
			var w := Vector2(q[0], q[1])
			var lerps := []
			for t: float in TS:
				lerps.append(FV2(v.lerp(w, t)))
			var mts := []
			for d: float in [0.0, 0.5, 10.0]:
				mts.append(FV2(v.move_toward(w, d)))
			rows.append({"v": FV2(v), "w": FV2(w), "dot": F(v.dot(w)), "cross": F(v.cross(w)),
				"distance_to": F(v.distance_to(w)), "distance_squared_to": F(v.distance_squared_to(w)),
				"direction_to": FV2(v.direction_to(w)), "angle_to": F(v.angle_to(w)), "lerp": lerps,
				"move_toward": mts})
	S["vector2_pairs"] = rows
	rows = []
	for p in V2S:
		var v := Vector2(p[0], p[1])
		for l: float in LIMITS:
			rows.append([FV2(v), F(l), FV2(v.limit_length(l))])
	S["vector2_limit_length"] = rows
	var axes := [Vector3(0, 1, 0), Vector3(1, 0, 0), Vector3(0, 0, 1), Vector3(1, 1, 1).normalized()]
	rows = []
	for p in V3S:
		var v := Vector3(p[0], p[1], p[2])
		var rot := []
		for ax: Vector3 in axes:
			for a: float in ANGLES:
				rot.append(FV3(v.rotated(ax, a)))
		rows.append({"v": FV3(v), "length": F(v.length()), "length_squared": F(v.length_squared()),
			"normalized": FV3(v.normalized()), "is_normalized": v.is_normalized(), "rotated": rot})
	S["vector3"] = rows
	rows = []
	for p in V3S:
		for q in V3W:
			var v := Vector3(p[0], p[1], p[2])
			var w := Vector3(q[0], q[1], q[2])
			var lerps := []
			for t: float in TS:
				lerps.append(FV3(v.lerp(w, t)))
			var mts := []
			for d: float in [0.0, 0.5, 10.0]:
				mts.append(FV3(v.move_toward(w, d)))
			rows.append({"v": FV3(v), "w": FV3(w), "dot": F(v.dot(w)), "cross": FV3(v.cross(w)),
				"distance_to": F(v.distance_to(w)), "distance_squared_to": F(v.distance_squared_to(w)),
				"direction_to": FV3(v.direction_to(w)), "angle_to": F(v.angle_to(w)),
				"signed_angle_to_up": F(v.signed_angle_to(w, Vector3.UP)), "lerp": lerps, "move_toward": mts})
	S["vector3_pairs"] = rows
	rows = []
	for p in V3S:
		var v := Vector3(p[0], p[1], p[2])
		for l: float in LIMITS:
			rows.append([FV3(v), F(l), FV3(v.limit_length(l))])
	S["vector3_limit_length"] = rows
	rows = []
	for p in V2E:
		var v := Vector2(p[0], p[1])
		var rot := []
		for a: float in ANGLES:
			rot.append(FV2(v.rotated(a)))
		var lim := []
		for l: float in LIMITS:
			lim.append(FV2(v.limit_length(l)))
		_quiet()
		var nz := v.normalized()
		var nlog := _take()
		var dz := Vector2.ZERO.direction_to(v)
		var dlog := _take()
		rows.append({"v": FV2(v), "length": F(v.length()), "length_squared": F(v.length_squared()),
			"normalized": FV2(nz), "angle": F(v.angle()), "is_normalized": v.is_normalized(),
			"rotated": rot, "limit_length": lim, "log": nlog, "direction_from_zero": FV2(dz), "direction_log": dlog})
	S["vector2_edge"] = rows
	rows = []
	for p in V2S + V2E:
		var v := Vector2(p[0], p[1])
		rows.append({"v": FV2(v), "is_finite": v.is_finite(), "is_zero_approx": v.is_zero_approx(),
			"abs": FV2(v.abs()), "round": FV2(v.round()), "sign": FV2(v.sign()),
			"clamp_unit": FV2(v.clamp(Vector2(-1, -1), Vector2(1, 1))), "min_half": FV2(v.min(Vector2(0.5, 0.5))),
			"max_half": FV2(v.max(Vector2(0.5, 0.5)))})
	S["vector2_more"] = rows
	rows = []
	for a: float in ANGLES + [0.1, -1.5, 100.0, NAN, INF]:
		rows.append([F(a), FV2(Vector2.from_angle(a))])
	S["vector2_from_angle"] = rows
	rows = []
	for pq in APPROX:
		var v := Vector2(pq[0][0], pq[0][1])
		var w := Vector2(pq[1][0], pq[1][1])
		rows.append([FV2(v), FV2(w), v.is_equal_approx(w), w.is_equal_approx(v)])
	S["vector2_approx"] = rows
	rows = []
	for p in V3E:
		var v := Vector3(p[0], p[1], p[2])
		var rot := []
		for ax: Vector3 in axes:
			for a: float in ANGLES:
				rot.append(FV3(v.rotated(ax, a)))
		var lim := []
		for l: float in LIMITS:
			lim.append(FV3(v.limit_length(l)))
		_quiet()
		var nz := v.normalized()
		var nlog := _take()
		var dz := Vector3.ZERO.direction_to(v)
		var dlog := _take()
		rows.append({"v": FV3(v), "length": F(v.length()), "length_squared": F(v.length_squared()),
			"normalized": FV3(nz), "is_normalized": v.is_normalized(), "rotated": rot,
			"limit_length": lim, "log": nlog, "direction_from_zero": FV3(dz), "direction_log": dlog})
	S["vector3_edge"] = rows
	rows = []
	for p in V3S + V3E:
		var v := Vector3(p[0], p[1], p[2])
		rows.append({"v": FV3(v), "is_finite": v.is_finite(), "is_zero_approx": v.is_zero_approx(),
			"abs": FV3(v.abs()), "round": FV3(v.round()), "sign": FV3(v.sign()),
			"clamp_unit": FV3(v.clamp(Vector3(-1, -1, -1), Vector3(1, 1, 1))),
			"min_half": FV3(v.min(Vector3(0.5, 0.5, 0.5))), "max_half": FV3(v.max(Vector3(0.5, 0.5, 0.5)))})
	S["vector3_more"] = rows
	rows = []
	for pq in APPROX:
		var v := Vector3(pq[0][0], pq[0][1], 0.5)
		var w := Vector3(pq[1][0], pq[1][1], 0.5)
		rows.append([FV3(v), FV3(w), v.is_equal_approx(w), w.is_equal_approx(v)])
	S["vector3_approx"] = rows
	rows = []
	for p in V3S + V3E:
		var v := Vector3(p[0], p[1], p[2])
		var out := []
		for n in SLIDE_NORMALS:
			out.append(FV3(v.slide(Vector3(n[0], n[1], n[2]))))
		rows.append([FV3(v), out])
	S["vector3_slide"] = rows
	var ax_rows := []
	for ax: Vector3 in axes:
		ax_rows.append(FV3(ax))
	var slide_rows := []
	for n in SLIDE_NORMALS:
		slide_rows.append(FV3(Vector3(n[0], n[1], n[2])))
	_write("vector.json", {"about": "Vector2 / Vector3 (float32 components; inputs and outputs as widened " +
		"bits). vector2: length, length_squared, normalized, angle, is_normalized, rotated(a) for each of " +
		"angles. vector3: rotated(axis, a) for each of axes, then each of angles (axis-major). *_pairs: v with w: " +
		"dot, cross, distance_to, distance_squared_to, direction_to, angle_to (vector3: signed_angle_to(w, UP) " +
		"too), lerp(w, t) for each of ts, move_toward(w, d) for d 0, 0.5, 10. *_limit_length: [v, length, out]. " +
		"*_edge: the rows of vector2 / vector3 for infinities, NaN, squares past or under float32 and -0.0, with " +
		"limit_length(l) for each of limits, the log of normalized() (Godot's error for a vector that is not " +
		"finite), ZERO.direction_to(v) and its log. *_more: is_finite, is_zero_approx, abs, round, sign, " +
		"clamp((-1, -1), (1, 1)), min((0.5, 0.5)) and max((0.5, 0.5)) (vector3 alike). vector2_from_angle: " +
		"[angle, Vector2.from_angle(angle)]. *_approx: [v, w, v.is_equal_approx(w), w.is_equal_approx(v)]. " +
		"vector3_slide: [v, [v.slide(n) for each of slide_normals]]. Godot narrows angle and weight arguments to " +
		"float32 before it uses them.",
		"angles": FL(ANGLES), "ts": FL(TS), "axes": ax_rows, "limits": FL(LIMITS), "slide_normals": slide_rows}, S)


# --- color.json ---------------------------------------------------------------------------------------------------

func _make_color() -> void:
	var S := {}
	var rows := []
	for s: String in ["ff8000", "#ff8000", "FF8000", "#FF8000", "f80", "#f80", "f808", "#f808", "ff800080",
			"#ff800080", "#000", "#fff", "#ffffffff", "#00000000", "67b2e6", "#7f7f7f", "#808080", "#010203", "",
			"#", "12", "#12345", "1234567", "#gg0000", "zzzzzz", "#ff80000", "  ff8000", "#ff8000 ", "#FfA",
			"1g0000", "#1g0000", "ff80001g", "ff8000g1", "#ggg", "\u0130\u0131\u0166", "\U01F60000", "#0f0g",
			"\u00ff00ff"]:
		_quiet()
		var valid := Color.html_is_valid(s)
		var c := Color.html(s)
		rows.append([T(s), valid, FC(c), _take()])
	S["html"] = rows
	rows = []
	for s: String in GAME_COLORS:
		rows.append([s, FC(Color(s)), FC(Color.html(s))])
	S["string_ctor"] = rows
	S["named"] = [["WHITE", FC(Color.WHITE)], ["BLACK", FC(Color.BLACK)], ["TRANSPARENT", FC(Color.TRANSPARENT)]]
	var colors := [Color(1, 0.5, 0), Color(0.2, 0.4, 0.6, 0.8), Color(0, 0, 0, 0), Color(1, 1, 1, 1),
		Color(1.5, -0.2, 0.5, 2), Color(0.5 / 255.0, 1.5 / 255.0, 127.5 / 255.0, 0.5),
		Color(0.001, 0.999, 0.998, 0.002), Color.html("67b2e6"), Color(0.05, 0.05, 0.07),
		Color(128.0 / 255.0, 127.0 / 255.0, 254.5 / 255.0, 0.25)]
	var other := Color(0.1, 0.9, 0.3, 0.5)
	rows = []
	for c: Color in colors:
		var dk := []
		var lt := []
		for a: float in AMOUNTS:
			dk.append(FC(c.darkened(a)))
			lt.append(FC(c.lightened(a)))
		var lp := []
		for t: float in [0.0, 0.3, 0.5, 1.0, 2.0, -1.0]:
			lp.append(FC(c.lerp(other, t)))
		rows.append({"c": FC(c), "to_html": c.to_html(), "to_html_no_alpha": c.to_html(false), "darkened": dk,
			"lightened": lt, "lerp_to": FC(other), "lerp": lp, "with_alpha_quarter": FC(Color(c, 0.25))})
	S["colors"] = rows
	rows = []
	for e in COLOR_EDGES:
		var c := Color(e[0], e[1], e[2], e[3])
		rows.append([FC(c), c.to_html(), c.to_html(false)])
	S["to_html_edge"] = rows
	_write("color.json", {"about": "Color (float32 r, g, b, a as widened bits). html: [text, html_is_valid, " +
		"Color.html(text), log]. string_ctor: the game's Color(\"rrggbb\") constants, [text, Color(text), " +
		"Color.html(text)]. named: Godot's constants. colors: to_html(), to_html(false), darkened(a) and " +
		"lightened(a) for each of amounts, lerp(lerp_to, t) for t 0, 0.3, 0.5, 1, 2, -1, Color(c, 0.25). " +
		"to_html_edge: [c, to_html(), to_html(false)] for channels past what a byte holds (NaN, infinities, " +
		"past int32 once times 255: what Godot's x86-64 build writes).",
		"amounts": FL(AMOUNTS)}, S)


# --- files.json: user:// as FileAccess and DirAccess treat it (the tests' MemoryFileStore) --------------------------

func _make_files() -> void:
	DirAccess.make_dir_recursive_absolute(FS)
	_fs_clear("")
	_quiet()
	var abs_fs := ProjectSettings.globalize_path(FS)
	var rows := []
	for st: Array in FILE_STEPS:
		var op: String = st[0]
		var path: String = FS if st[1] == "" else FS + "/" + st[1]
		var result: Variant = null
		match op:
			"write", "write_bytes":
				var f := FileAccess.open(path, FileAccess.WRITE)
				result = f != null
				if f != null:
					if op == "write":
						f.store_string(st[2])
					else:
						f.store_buffer(PackedByteArray(st[2]))
					f.close()
			"read":
				var f := FileAccess.open(path, FileAccess.READ)
				result = null if f == null else T(f.get_as_text())
			"read_bytes":
				var f := FileAccess.open(path, FileAccess.READ)
				result = null if f == null else f.get_buffer(f.get_length()).hex_encode()
			"exists":
				result = FileAccess.file_exists(path)
			"rename":
				result = DirAccess.rename_absolute(path, FS + "/" + st[2])
			"remove":
				result = DirAccess.remove_absolute(path)
			"list":
				var names := []
				for n: String in DirAccess.get_files_at(path):
					names.append(T(n))
				result = names
			"make_dir":
				result = DirAccess.make_dir_absolute(path)
			_:
				_fail("files: unknown step " + op)
		var log := []
		for line in _take():
			if line is String:
				line = String(line).replace(abs_fs, FS)
				for root in ["tmp", "home", "root"]:
					if String(line).contains("/" + root + "/"):
						_fail("files: a log line names a machine path")
						line = "(a machine path)"
			log.append(line)
		var data: Variant = T(st[2]) if st[2] is String else st[2]
		rows.append([op, T(st[1]), data, result, _fs_state(), log])
	_fs_clear("")
	DirAccess.remove_absolute(FS)
	_write("files.json", {"about": "user:// as Godot's FileAccess and DirAccess treat it, step by step in one " +
		"folder (fs): [op, name, data, result, files, log]. ops: write (FileAccess WRITE + store_string(data), " +
		"result: opened), write_bytes (+ store_buffer), read (get_as_text(); null when the open fails), " +
		"read_bytes (get_buffer(get_length()) as hex; null the same), exists (FileAccess.file_exists), rename " +
		"(DirAccess.rename_absolute(name, data): an Error code, 0 OK), remove (DirAccess.remove_absolute: an " +
		"Error code), list (DirAccess.get_files_at), make_dir (DirAccess.make_dir_absolute). files: every file " +
		"in the folder after the step, hidden ones too, [path, bytes as hex], sorted by path. log: what Godot " +
		"printed (the folder's machine path written as fs).", "fs": FS}, {"steps": rows})


## Every file in the probe folder (and its sub folders, hidden files too) as [path, hex], sorted by path.
func _fs_state() -> Array:
	var out := []
	_fs_walk("", out)
	out.sort_custom(func(a: Array, b: Array) -> bool: return String(a[2]) < String(b[2]))
	var rows := []
	for e: Array in out:
		rows.append([e[0], e[1]])
	return rows


func _fs_walk(rel: String, out: Array) -> void:
	var d := DirAccess.open(FS if rel == "" else FS + "/" + rel)
	if d == null:
		return
	d.include_hidden = true
	var files: Array[String] = []
	var dirs: Array[String] = []
	d.list_dir_begin()
	var n := d.get_next()
	while n != "":
		if d.current_is_dir():
			dirs.append(n)
		else:
			files.append(n)
		n = d.get_next()
	d.list_dir_end()
	for f in files:
		var r := f if rel == "" else rel + "/" + f
		out.append([T(r), FileAccess.get_file_as_bytes(FS + "/" + r).hex_encode(), r])
	for s in dirs:
		_fs_walk(s if rel == "" else rel + "/" + s, out)


## Removes every file and folder inside the probe folder (a run before this one may have left some).
func _fs_clear(rel: String) -> void:
	var d := DirAccess.open(FS if rel == "" else FS + "/" + rel)
	if d == null:
		return
	d.include_hidden = true
	var names: Array[String] = []
	var dirs: Array[String] = []
	d.list_dir_begin()
	var n := d.get_next()
	while n != "":
		if d.current_is_dir():
			dirs.append(n)
		else:
			names.append(n)
		n = d.get_next()
	d.list_dir_end()
	for f in names:
		DirAccess.remove_absolute(FS + "/" + (f if rel == "" else rel + "/" + f))
	for s in dirs:
		var r := s if rel == "" else rel + "/" + s
		_fs_clear(r)
		DirAccess.remove_absolute(FS + "/" + r)


# --- sort.json: Array.sort(), Array.sort_custom() and the packed arrays' sort() (SortArray) -----------------------

## McIlroy's adversary ("A Killer Adversary for Quicksort") run against this Godot's own sort: keys that take its
## quicksort 2 * log2(n) levels deep, so that the heapsort it falls back to runs (n = 40, 64, 100, 257).
const SORT_KILLERS := [
	[1, 2, 3, 34, 36, 5, 32, 7, 37, 9, 33, 11, 39, 13, 31, 15, 35, 17, 29, 38, 0, 4, 6, 8, 10, 12, 14, 16, 18, 30, 27,
	28, 25, 26, 23, 24, 21, 22, 19, 20],
	[1, 2, 3, 61, 53, 5, 51, 7, 57, 9, 49, 11, 63, 13, 47, 15, 55, 17, 45, 19, 59, 21, 43, 62, 60, 58, 56, 54, 52, 50,
	48, 46, 0, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 44, 41, 42, 39, 40, 37, 38, 35, 36, 33, 34, 31, 32, 29, 30, 27,
	28, 25, 26, 23, 24],
	[1, 2, 3, 85, 71, 5, 69, 7, 99, 9, 67, 11, 83, 13, 65, 15, 91, 17, 63, 19, 81, 21, 61, 98, 96, 94, 92, 90, 88, 86,
	84, 82, 80, 78, 76, 74, 72, 70, 68, 66, 64, 95, 79, 89, 77, 97, 75, 87, 73, 93, 0, 4, 6, 8, 10, 12, 14, 16, 18,
	20, 22, 62, 59, 60, 57, 58, 55, 56, 53, 54, 51, 52, 49, 50, 47, 48, 45, 46, 43, 44, 41, 42, 39, 40, 37, 38, 35,
	36, 33, 34, 31, 32, 29, 30, 27, 28, 25, 26, 23, 24],
	[1, 2, 158, 208, 4, 232, 6, 156, 8, 206, 10, 154, 12, 244, 14, 152, 16, 204, 18, 150, 20, 230, 22, 148, 24, 202,
	26, 146, 28, 250, 30, 144, 255, 253, 251, 249, 247, 245, 243, 241, 239, 237, 235, 233, 231, 229, 227, 225, 223,
	221, 219, 217, 215, 213, 211, 209, 207, 205, 203, 201, 199, 197, 195, 193, 191, 189, 187, 185, 183, 181, 179, 177,
	175, 173, 171, 169, 167, 165, 163, 161, 159, 157, 155, 153, 151, 149, 147, 200, 228, 198, 242, 196, 226, 194, 256,
	192, 224, 190, 240, 188, 222, 186, 248, 184, 220, 182, 238, 180, 218, 178, 252, 176, 216, 174, 236, 172, 214, 170,
	246, 168, 212, 166, 234, 164, 210, 162, 254, 160, 0, 3, 5, 7, 9, 11, 13, 15, 17, 19, 21, 23, 25, 27, 29, 31, 145,
	142, 143, 140, 141, 138, 139, 136, 137, 134, 135, 132, 133, 130, 131, 128, 129, 126, 127, 124, 125, 122, 123, 120,
	121, 118, 119, 116, 117, 114, 115, 112, 113, 110, 111, 108, 109, 106, 107, 104, 105, 102, 103, 100, 101, 98, 99,
	96, 97, 94, 95, 92, 93, 90, 91, 88, 89, 86, 87, 84, 85, 82, 83, 80, 81, 78, 79, 76, 77, 74, 75, 72, 73, 70, 71,
	68, 69, 66, 67, 64, 65, 62, 63, 60, 61, 58, 59, 56, 57, 54, 55, 52, 53, 50, 51, 48, 49, 46, 47, 44, 45, 42, 43,
	40, 41, 38, 39, 36, 37, 34, 35, 32, 33]]


func _make_sort() -> void:
	var S := {}
	var rows := []
	for keys: Array in _sort_key_lists():
		var r := _sort_by_key(keys, "lt")
		if not r["log"].is_empty():
			_fail("sort: a strict comparator printed %s" % str(r["log"]))
		rows.append([keys, r["ids"], r["calls"], r["fnv"], r["trace"] if keys.size() <= 12 else null])
	S["custom"] = rows
	rows = []
	var bad_lists := [[1, 1, 1], [2, 1, 2, 1, 2], [], [5]]
	for n in [16, 17, 20, 40, 100]:
		var equal := []
		var few := []
		for i in n:
			equal.append(1)
			few.append((i * 7 + 3) % 4)
		bad_lists.append(equal)
		bad_lists.append(few)
	for less: String in ["le", "true"]:
		for keys: Array in bad_lists:
			var r := _sort_by_key(keys, less)
			rows.append([less, keys, r["ids"], r["calls"], r["fnv"], r["log"]])
	S["bad"] = rows
	rows = []
	for a: Array in _sort_variant_lists():
		var b := a.duplicate()
		_quiet()
		b.sort()
		rows.append([V(a), V(b), _take()])
	S["variant"] = rows
	S["packed"] = _sort_packed()
	_write("sort.json", {"about": "Godot's sort (core/templates/sort_array.h): an introsort, insertion sort up " +
		"to 16 elements, NOT stable past them. custom: [keys, ids, calls, fnv, trace]: [key, id] items (id = the " +
		"index in keys) sorted with sort_custom(func(x, y): return x[0] < y[0]); ids = the ids in the order it " +
		"left them; every call of the comparator was (x id, y id): calls = how many, fnv = FNV-1a (32 bits, " +
		"offset 2166136261, prime 16777619) over x id then y id of each call in order, trace = the calls for 12 " +
		"keys or fewer. bad: [less, keys, ids, calls, fnv, log] with comparators that are not a strict order " +
		"(le: x[0] <= y[0], true: always true), which make Godot print its error and stop that scan. variant: " +
		"[array, array.sort(), log] (Variant's <). packed: [kind, input, sorted] for PackedFloat64Array " +
		"(float bits), PackedInt64Array (int64 texts) and PackedStringArray."}, S)


## sort_custom of [key, id] items by key with a comparator that records its calls ("lt", "le" or "true").
func _sort_by_key(keys: Array, less: String) -> Dictionary:
	var items := []
	for i in keys.size():
		items.append([keys[i], i])
	var trace := []
	var cmp: Callable
	match less:
		"lt":
			cmp = func(x: Array, y: Array) -> bool:
				trace.append([x[1], y[1]])
				return x[0] < y[0]
		"le":
			cmp = func(x: Array, y: Array) -> bool:
				trace.append([x[1], y[1]])
				return x[0] <= y[0]
		"true":
			cmp = func(x: Array, y: Array) -> bool:
				trace.append([x[1], y[1]])
				return true
	_quiet()
	items.sort_custom(cmp)
	var printed := _take()
	var ids := []
	for e in items:
		ids.append(e[1])
	var h := 2166136261
	for c in trace:
		h = ((h ^ int(c[0])) * 16777619) & 0xFFFFFFFF
		h = ((h ^ int(c[1])) * 16777619) & 0xFFFFFFFF
	return {"ids": ids, "calls": trace.size(), "fnv": h, "trace": trace, "log": printed}


## Key lists for the custom section: seeded random ones (few distinct keys or many), long ones, patterns, and
## the killers with ties added (key / 3, key % 5).
func _sort_key_lists() -> Array:
	var lists := [[3, 3, 1], [1, 2], [2, 1], [1, 1], [0], []]
	var rng := RandomNumberGenerator.new()
	rng.seed = 4072
	for i in 120:
		var n := rng.randi_range(0, 100)
		var kr: int = [1, 3, 9, 1000000][rng.randi_range(0, 3)]
		var keys := []
		for k in n:
			keys.append(rng.randi_range(0, kr))
		lists.append(keys)
	for n in [200, 1000]:
		var few := []
		for k in n:
			few.append(rng.randi_range(0, 3))
		lists.append(few)
		var distinct := []
		for k in n:
			distinct.append(k * 10 + rng.randi_range(0, 9))
		for k in range(n - 1, 0, -1):
			var j := rng.randi_range(0, k)
			var t: int = distinct[k]
			distinct[k] = distinct[j]
			distinct[j] = t
		lists.append(distinct)
	for n in [16, 17, 33, 64, 100]:
		var up := []
		var down := []
		var equal := []
		var pipe := []
		var mod7 := []
		for i in n:
			up.append(i)
			down.append(n - i)
			equal.append(5)
			pipe.append(i if i < n / 2 else n - i)
			mod7.append(i % 7)
		lists.append_array([up, down, equal, pipe, mod7])
	for k: Array in SORT_KILLERS:
		lists.append(k)
		var third := []
		var five := []
		for x: int in k:
			third.append(x / 3)
			five.append(x % 5)
		lists.append(third)
		lists.append(five)
	return lists


## Arrays for Array.sort() (Variant's <): numbers with ties (1 and 1.0, 0, 0.0 and -0.0), strings by code point,
## mixed types, nested arrays, NaN, then seeded ones past 16 elements.
func _sort_variant_lists() -> Array:
	var nan: float = NAN
	var lists := [
		[3, 1.5, 2, 1, 1.0, 2.0, -0.0, 0, 0.0, -1, 1.5, 3.0],
		["b", "a", "B", "\u00e9", "\U01F600", "", "aa", "a", "\uFF01", "\uE000", "Z", "ab", "\uD7FF", "\U010000"],
		[true, false, null, 1, 0, "x", 0.5, null, true, 0, false],
		[[2, 1], [1, 2], [1], [], [1, "a"], [1, 1.5], [1, 2.0], [1, null], [null], [true], [1, [0]], [1, [0, 1]]],
		[{"a": 1}, {"b": 2}, 1, {"a": 0}, [], "s", null],
		[nan, 1.0, 0.5, nan, -1.0, 2.0, -INF, INF, 0.0, -0.0],
		[[{"a": 1}], [{"a": 0}], [1], ["x"], [[1]], [null], [false], [0.5], [true], [""], [[]], [{}]],
		[[1, 2], [1, 2.0], [1.0, 2], [1, 2], [0, 9], [0, 9.0]],
		[],
		[7],
	]
	var rng := RandomNumberGenerator.new()
	rng.seed = 7402
	var words := ["", "a", "b", "A", "aa", "ab", "\u00e9", "\U01F600", "z"]
	var mixed := [null, true, false, 0, 1, 2, -1, 0.0, 0.5, 1.0, 2.0, -0.0, "", "a", "b", [], [0], [1], [0, 1],
		["a"], [1.0], {"k": 1}, {}]
	for i in 30:
		var n := rng.randi_range(17, 60)
		var a := []
		for k in n:
			match i % 4:
				0:
					a.append(rng.randi_range(-3, 3) if rng.randi_range(0, 1) == 0 else rng.randi_range(-6, 6) * 0.5)
				1:
					a.append(words[rng.randi_range(0, words.size() - 1)])
				2:
					a.append([rng.randi_range(0, 2), rng.randi_range(0, 2) if rng.randi_range(0, 3) > 0 else 1.0])
				3:
					a.append(mixed[rng.randi_range(0, mixed.size() - 1)])
		lists.append(a)
	return lists


## PackedFloat64Array / PackedInt64Array / PackedStringArray sort(): [kind, input, sorted].
func _sort_packed() -> Array:
	var rows := []
	var nan: float = NAN
	var rng := RandomNumberGenerator.new()
	rng.seed = 5150
	var floats := [[0.0, -0.0, 1.0, -0.0, 0.0, 0.5], [nan, 1.0, nan, 0.0, -1.0], [3.0, 1.0, 2.0]]
	for i in 8:
		var f := []
		for k in rng.randi_range(17, 50):
			f.append([0.0, -0.0, 1.0, -1.0, 0.5, nan, INF, -INF][rng.randi_range(0, 7)])
		floats.append(f)
	for f: Array in floats:
		var pf := PackedFloat64Array(f)
		_quiet()
		pf.sort()
		if not _take().is_empty():
			_fail("sort: PackedFloat64Array.sort() printed an error")
		rows.append(["float64", FL(f), FL(Array(pf))])
	for i in 4:
		var a := []
		for k in rng.randi_range(5, 40):
			a.append(rng.randi_range(-5, 5) * 1000000000000)
		var pi64 := PackedInt64Array(a)
		pi64.sort()
		var out := []
		for x in pi64:
			out.append(str(x))
		var inp := []
		for x in a:
			inp.append(str(x))
		rows.append(["int64", inp, out])
	var words := ["b", "a", "B", "\u00e9", "\U01F600", "", "aa", "\uFF01", "\uE000", "Z", "\uD7FF", "\U010000", "a"]
	var ps := PackedStringArray(words)
	ps.sort()
	var tw := []
	for w: String in words:
		tw.append(T(w))
	var to := []
	for w: String in ps:
		to.append(T(w))
	rows.append(["string", tw, to])
	return rows
