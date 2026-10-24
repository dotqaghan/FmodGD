#!/usr/bin/env python
"""
A tool to translate the C++ API of FMOD into a single C# class. This exists as I personally did not like the C# API that
FMOD provides for reasons such as it littering code completion, not following standard naming conventions and I also 
wanted to make use of LibraryImport instead of DllImport. Depends on libclang to function.
"""
import argparse
import ast
import ctypes.util
import functools
import glob
import operator
import os
from pathlib import Path
import re
import subprocess

import clang.cindex

ACRONYMS = {
    "DSP": "Dsp", "GUID": "Guid", "CPU": "Cpu", "HRTF": "Hrtf", "LFE": "Lfe", "PCM": "Pcm", "VCA": "Vca", "ASIO": "Asio",
    "MPEG": "Mpeg", "ADPCM": "Adpcm", "XMA": "Xma", "FADPCM": "Fadpcm", "FSB": "Fsb", "MIDI": "Midi", "HTML5": "Html5",
    "UWP": "Uwp", "HTTP": "Http", "EOF": "Eof", "OK": "Ok", "API": "Api", "ID": "Id", "3D": "3D", "2D": "2D", "DB": "Db"
}

TYPE_MAP = {
    "void": "void", "int": "int", "unsigned int": "uint", "short": "short", "unsigned short": "ushort", "char": "sbyte", 
    "unsigned char": "byte", "float": "float", "double": "double", "FMOD_BOOL": "int", "bool": "bool", "size_t": "nuint",
    "unsigned long long": "ulong", "long long": "long", "unsigned long": "uint", "long": "int",
}

CS_PRIMITIVES = {
    "void", "int", "uint", "short", "ushort", "sbyte", "byte", "float", "double", "bool", "nuint", "ulong", "long", 
    "IntPtr", "UIntPtr", "string"
}

COLLIDING_CORE_STUDIO_TYPES: set[str] = set()
FMOD_HANDLE_TYPES: set[str] = set()
FIXED_BUFFER_PRIMITIVES = { "byte", "sbyte", "char", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "bool" }

CS_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
    "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
    "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
    "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected",
    "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
    "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
    "using", "virtual", "void", "volatile", "while"
}

# you wouldn't want to scroll right here
_KNOWN_SUBWORDS_RAW = [
    "0", "1", "2", "2d", "3", "3d", "4", "5", "6", "7", "8", "9", "aaudio", "absolute", "access", "accurate", "active", "add", "additive", "adpcm", "advanced", "affinity", "ahead", "aiff", "align", "alignment", "all", "alley", "alloc", "allocated", "allocation", "alloced", "allow", "already", "alsa", "ambient", "amp", "analyzing", "angle", "api", "arena", "array", "as", "asf", "asio", "async", "at", "at9", "attach", "attack", "attenuation", "attribs", "attributes", "audibility", "audible", "audio", "auditorium", "auth", "auto", "automatic", "aux", "axis", "back", "bad", "band", "bank", "bar", "bathroom", "beat", "becomes", "behavior", "biased", "bidi", "binary", "bit", "bits", "blackman", "blend", "block", "blocking", "bool", "boolean", "buffer", "buffered", "buffering", "buffers", "build", "bus", "by", "bypass", "bytes", "call", "callback", "callbacks", "camera", "cancel", "cant", "capacity", "capture", "card", "carpet", "carpetted", "cave", "cb", "ceiling", "cell", "center", "centroid", "ch0", "ch1", "ch2", "ch3", "ch4", "ch5", "ch6", "ch7", "ch8", "ch9", "change", "changed", "channel", "channels", "chk", "chorus", "city", "clean", "cleanup", "clip", "clock", "close", "closest", "code", "codec", "codecs", "command", "commands", "comment", "common", "complex", "compress", "compressed", "compression", "concert", "cone", "config", "connect", "connected", "connecting", "connection", "control", "controlled", "controller", "convolution", "cooldown", "copy", "core", "corridor", "could", "count", "cpu", "create", "created", "creator", "critical", "crossover", "cubic", "curr", "current", "cust", "custom", "cut", "data", "db", "debug", "decay", "decode", "decompress", "def", "default", "deferred", "delay", "delete", "density", "depth", "deregister", "desc", "description", "destroy", "destroyed", "detach", "detect", "device", "dft", "dialog", "diffusion", "direct", "direction", "disabled", "disconnect", "disconnected", "discrete", "disk", "display", "distance", "distortion", "distributed", "dls", "dma", "dolby", "done", "dont", "doppler", "double", "down", "driver", "drivers", "dry", "dsp", "duty", "dynamic", "dynamics", "early", "echo", "effects", "ejected", "elevation", "enable", "enabled", "encryption", "end", "entry", "eof", "eq", "error", "err", "errors", "event", "ex", "exclusive", "expand", "exponent", "expression", "extent", "external", "extra", "extreme", "face", "factor", "fade", "fader", "fadpcm", "fail", "failed", "fast", "feed", "feeder", "fft", "file", "filter", "final", "finite", "flac", "flags", "flange", "float", "flush", "fmod", "force", "forest", "format", "forward", "found", "foundation", "fraction", "frame", "free", "freq", "frequency", "from", "front", "fsb", "func", "function", "functions", "gain", "game", "generic", "geometry", "get", "global", "go", "goes", "granularity", "group", "grouping", "groups", "guid", "hall", "hallway", "hamming", "handed", "handle", "hangar", "hanning", "hardware", "harris", "has", "head", "header", "height", "hex", "high", "histogram", "hop", "hrtf", "http", "hwnd", "icecast", "id", "idle", "ids", "ignore", "imag", "immediate", "in", "inclusion", "inclusive", "index", "inf", "info", "init", "initial", "initialization", "initialize", "initialized", "input", "inputs", "instance", "int", "integer", "integrated", "internal", "interp", "invalid", "inverse", "ir", "is", "it", "key", "label", "labeled", "last", "late", "left", "len", "length", "lerp", "level", "levels", "lfe", "limiter", "line", "linear", "linked", "list", "listener", "listeners", "live", "living", "load", "loaded", "loading", "lock", "locked", "log", "long", "look", "loop", "lost", "lot", "loudness", "low", "lower", "lowest", "lrc", "makeup", "manager", "many", "mapping", "marker", "mask", "master", "matrix", "max", "media", "medium", "mem", "memory", "metadata", "meter", "metering", "method", "mid", "midi", "min", "minimum", "mismatch", "missing", "mix", "mixer", "mod", "mode", "momentary", "mono", "mountains", "move", "mpeg", "ms", "multi", "music", "mute", "name", "needs", "nested", "net", "network", "nnaudio", "no", "non", "none", "normal", "normalize", "normalized", "not", "notch", "nrt", "num", "number", "object", "objects", "occlusion", "of", "off", "ogg", "ohaudio", "ok", "oneshot", "only", "open", "operation", "opt", "opus", "or", "order", "orientation", "orig", "oscillator", "other", "out", "output", "outputs", "overall", "overlap", "override", "padded", "pan", "param", "parameter", "parameters", "params", "parent", "parking", "parse", "part", "parts", "pass", "path", "pattern", "pause", "paused", "pcm", "peak", "peaking", "percent", "percentile", "perform", "period", "persistent", "personal", "phase", "piecewise", "pipe", "pitch", "plain", "platform", "playback", "play", "played", "playing", "plug", "plugin", "plugins", "point", "points", "policy", "polygon", "polyphony", "pool", "port", "pos", "position", "post", "pre", "prefer", "preset", "priority", "pro", "process", "profile", "profiler", "programmer", "prop", "propagate", "properties", "property", "proxy", "ptr", "pulse", "quad", "quarry", "query", "queue", "ramp", "random", "range", "rate", "ratio", "raw", "read", "real", "realloc", "rear", "rears", "record", "recording", "rect", "ref", "reference", "register", "reinitialize", "relative", "release", "remove", "replay", "request", "resampler", "reserved", "reset", "resonance", "resource", "response", "restarted", "result", "resume", "retrieve", "retrieved", "return", "reverb", "right", "rms", "rolloff", "room", "rotation", "row", "s3m", "sample", "samples", "save", "scale", "schedule", "sdk", "search", "seed", "seek", "seeking", "send", "separation", "server", "set", "settings", "sewer", "sfx", "shape", "shelf", "shift", "short", "should", "shoutcast", "show", "side", "sided", "sidechain", "signature", "silence", "simple", "size", "skew", "skip", "sl", "slope", "snapshot", "socket", "software", "sound", "source", "space", "spatial", "speaker", "speakers", "spectral", "spectrum", "speed", "spline", "spread", "square", "squared", "stack", "stall", "standard", "start", "started", "starting", "starving", "state", "stats", "steal", "stereo", "stolen", "stone", "stop", "stopped", "stopping", "str", "stream", "streaming", "string", "studio", "subsound", "subsounds", "suggested", "sum", "surround", "suspend", "sustain", "sustaining", "sync", "synchronous", "sys", "system", "systems", "tag", "tags", "tail", "taper", "tapered", "target", "tell", "temp", "tempo", "term", "thread", "three", "threshold", "thru", "time", "timestamps", "to", "too", "tools", "top", "total", "trace", "track", "tracking", "transceiver", "transmit", "tremolo", "triangle", "true", "truncated", "tty", "type", "uid", "underrun", "underwater", "unencrypted", "ungroup", "unimplemented", "uninitialized", "unique", "unit", "unknown", "unload", "unloaded", "unloading", "unlock", "unregister", "unsafe", "unsupported", "up", "update", "updated", "upper", "url", "usage", "use", "user", "utf16", "utf16be", "utf8", "val", "valid", "value", "values", "vca", "vector", "vel", "velocity", "version", "vertex", "vertices", "very", "vibration", "virtual", "voice", "vol", "volume", "vorbis", "warning", "was", "wav", "wave", "webaudio", "weight", "weighting", "wet", "width", "window", "winsonic", "word", "worklet", "world", "would", "write", "writer", "x", "xm", "xma", "y", "z", "zoom", "busy", "compressor", "hf", "inside", "maximizer", "maximum", "outside", "ready", "through", "with", "include", "included", "including", "binaural", "ambisonic", "ambisonics", "timeline"
]
KNOWN_SUBWORDS = set(_KNOWN_SUBWORDS_RAW)
_SORTED_SUBWORDS = sorted(_KNOWN_SUBWORDS_RAW, key=len, reverse=True)

_CAMEL_RE = re.compile(r'[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+|[A-Z]+|[0-9]+')

def learn_subwords(classes: dict[str, dict]) -> None:
    """Add to known subwords from C++ method names which are in camelCase."""        
    new_words = set()
    for cls in classes.values():
        for m in cls.get('methods', []):
            for w in  _CAMEL_RE.findall(m.get('name', '')):
                low = w.lower()
                if len(low) > 1 and low not in KNOWN_SUBWORDS: new_words.add(low)
    if new_words:
        global _SORTED_SUBWORDS
        KNOWN_SUBWORDS.update(new_words)
        _SORTED_SUBWORDS = sorted(KNOWN_SUBWORDS, key=len, reverse=True)
        _segment_compound.cache_clear()
        pascal_case.cache_clear()
        format_param.cache_clear()


@functools.lru_cache(maxsize=None)
def _segment_compound(word: str) -> list[str]:
    s = word.lower()
    if not s: return []
    memo: dict[str, list[str] | None] = {}
    
    def partition(text: str) -> list[str] | None:
        if not text: return []
        if text in memo: return memo[text]
        if text in KNOWN_SUBWORDS or (text.endswith('s') and text[:-1] in KNOWN_SUBWORDS):
            res = [text]
        else:
            res = next(([sub] + r for sub in _SORTED_SUBWORDS if text.startswith(sub) and (r := partition(text[len(sub):])) is not None), None)
        memo[text] = res
        return res

    return partition(s) or [s]

def _title(word: str) -> str:
    """Title-case a single word, preserving known acronym casing."""
    return ACRONYMS.get(word.upper()) or (word[0].upper() + word[1:].lower())
    
_PREFIX_RE = re.compile(r'^(?:FMOD_STUDIO_|FMOD_Studio_|FMOD_|fmod_)')

@functools.lru_cache(maxsize=None)
def pascal_case(ident: str) -> str:
    """Convert a C/C++ identifier to C# PascalCase, stripping FMOD prefixes."""
    ident = _PREFIX_RE.sub('', ident)
    words = [w for chunk in ident.split('_') if chunk for w in _segment_compound(chunk)]
    val = "".join(_title(w) for w in words)
    return f"_{val}" if val and val[0].isdigit() else val

@functools.lru_cache(maxsize=None)
def format_param(ident: str) -> str:
    """Convert a C parameter name to C# camelCase and escape reserved keywords."""
    words = [w for chunk in ident.split('_') if chunk for w in _segment_compound(chunk)]
    if not words:
        return ""
    val = words[0].lower() + "".join(_title(w) for w in words[1:])
    val = f"_{val}" if val[0].isdigit() else val
    return f"@{val}" if val in CS_KEYWORDS else val

def qualify_type_for_alias(cs_type: str, is_studio: bool, studio_cs_names: set[str]) -> str:
    """Qualify FMOD types with Fmod. or Fmod.Studio. for file-scoped using aliases."""
    stars = '*' * (len(cs_type) - len(cs_type.rstrip('*')))
    base = cs_type.rstrip('*').strip()
    if base in CS_PRIMITIVES or base.startswith('Fmod.') or base.startswith('System.'):
        return cs_type
    if is_studio and base in studio_cs_names:
        return f"Fmod.Studio.{base}{stars}"
    return f"Fmod.{base}{stars}"

def get_common_prefix(names: list[str]) -> str:
    """Find common prefix among multiple string identifiers, ending at an underscore."""
    prefix = os.path.commonprefix(names)
    idx = prefix.rfind('_')
    return prefix[:idx + 1] if idx != -1 else prefix

def format_enum_member(member_name: str, prefix: str) -> str:
    """Translate an enum member name by stripping the common prefix and converting to PascalCase."""
    name = member_name[len(prefix):] if prefix and member_name.startswith(prefix) else member_name
    return pascal_case(name)

def clean_header_comment(comment_text: str | None) -> str | None:
    if not comment_text: return None
    lines = []
    for line in comment_text.splitlines():
        line = line.strip()
        line = line.removeprefix("/*").removesuffix("*/").strip()
        line = line.removeprefix("//").strip()
        if line.startswith("*"):
            if re.match(r'^\*+$', line): continue
            line = line[1:].strip()
        if line and not re.match(r'^[=\*\-#\s\+]+$', line):
            lines.append(line)
    return "\n".join(lines) if lines else None

def format_comment(comment_text: str | None, indent_str: str = "    ", pad: bool = True) -> list[str]:
    cleaned = clean_header_comment(comment_text)
    if not cleaned: return []
    lines = [f"{indent_str}// {line}" for line in cleaned.split('\n')]
    return ["", *lines, ""] if pad else lines

def parse_error_strings(errors_header_path: str) -> dict[str, str]:
    path = Path(errors_header_path)
    if not path.exists(): return {}
    content = path.read_text(encoding='utf-8', errors='ignore')
    return {m.group(1): m.group(2) for m in re.finditer(r'case\s+(FMOD_ERR_\w+|FMOD_OK):\s*return\s*"(.*?)";', content)}

# Shared helpers used by generate_bindings

def _tuint_prefix(tuint: str) -> str:
    """Return the define-prefix for a typedef-uint enum name."""
    return tuint[:-5] if tuint.endswith("FLAGS") else tuint[:-4] if tuint.endswith("TYPE") else tuint

def get_matching_defines(tuint: str, parsed_data: dict) -> list[tuple[str, str]]:
    """Return [(name, value)] for every #define that belongs to *tuint*."""
    if tuint in parsed_data.get('typedef_uint_grouped_defines', {}):
        return parsed_data['typedef_uint_grouped_defines'][tuint]
    prefix = _tuint_prefix(tuint).rstrip("_") + "_"
    return [
        (d, v) for d, v in parsed_data['defines'].items()
        if d.startswith(prefix)
    ]

def _is_enclosed_in_parens(s: str) -> bool:
    if not (s.startswith("(") and s.endswith(")")):
        return False
    depth = 0
    for ch in s[:-1]:
        if ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
            if depth == 0: return False
    return depth == 1

_CAST_RE = re.compile(
    r'\(\s*(?:unsigned\s+int|unsigned\s+short|unsigned\s+long\s+long|unsigned\s+long|long\s+long|long|int|FMOD_\w+)\s*\)(?=\s*\S)'
)
_INT_SUFFIX_RE = re.compile(r'\b(0x[0-9a-fA-F]+|\d+)[uUlL]+\b')

def strip_c_syntax(expr: str) -> str:
    """Strip outer parens, C casts, and integer suffixes from an expression."""
    s = expr.strip()
    while _is_enclosed_in_parens(s):
        s = s[1:-1].strip()
    s = _CAST_RE.sub('', s)
    s = _INT_SUFFIX_RE.sub(r'\1', s).strip()
    while _is_enclosed_in_parens(s):
        s = s[1:-1].strip()
    return s

_AST_OPS = {
    ast.UAdd: operator.pos, ast.USub: operator.neg, ast.Invert: operator.invert,
    ast.Add: operator.add, ast.Sub: operator.sub, ast.Mult: operator.mul,
    ast.FloorDiv: operator.floordiv, ast.LShift: operator.lshift,
    ast.RShift: operator.rshift, ast.BitOr: operator.or_,
    ast.BitAnd: operator.and_, ast.BitXor: operator.xor,
}

def _eval_ast_node(node: ast.AST) -> int:
    match node:
        case ast.Expression(body=body):
            return _eval_ast_node(body)
        case ast.Constant(value=int(val)) if not isinstance(val, bool):
            return val
        case ast.UnaryOp(op=op, operand=operand) if type(op) in _AST_OPS:
            return _AST_OPS[type(op)](_eval_ast_node(operand))
        case ast.BinOp(left=left, op=op, right=right) if type(op) in _AST_OPS:
            return _AST_OPS[type(op)](_eval_ast_node(left), _eval_ast_node(right))
        case _:
            raise ValueError(f"Unsupported AST node: {type(node)}")

def safe_eval_expr(expr_str: str, defines: dict[str, str], visited: set[str] | None = None) -> int | None:
    current_visited = set(visited) if visited is not None else set()
    s = strip_c_syntax(expr_str)
    
    try:
        return int(s, 0)
    except ValueError:
        pass

    def _sub_define(m: re.Match) -> str:
        k = m.group(0)
        if k in defines and k not in current_visited:
            sub_val = safe_eval_expr(defines[k], defines, current_visited | {k})
            if sub_val is not None: return str(sub_val)
        return k

    s_sub = re.sub(r'\b[A-Za-z_][A-Za-z0-9_]*\b', _sub_define, s)
    
    try:
        tree = ast.parse(s_sub, mode='eval')
        return _eval_ast_node(tree)
    except Exception:
        return None

def resolve_constant(val_str: str, defines: dict[str, str], visited: set[str] | None = None) -> int:
    """Resolve a C constant string (possibly a named define) to an integer."""
    res = safe_eval_expr(val_str, defines, visited)
    return res if res is not None else 1

def format_macro_expr(
    raw_val: str,
    parsed_data: dict,
    c_prefix: str,
    matching_define_names: set[str],
    enum_member_map: dict[str, str] | None = None
) -> str:
    """Strip C casts and replace known define names with their C# equivalents."""
    val = strip_c_syntax(raw_val)

    defines = parsed_data.get('defines', {})
    def _replace_ident(match: re.Match) -> str:
        k = match.group(0)
        if k in matching_define_names:
            return format_enum_member(k, c_prefix)
        if enum_member_map and k in enum_member_map:
            return enum_member_map[k]
        if k in defines:
            return pascal_case(k)
        return k

    return re.sub(r'\b[A-Za-z_][A-Za-z0-9_]*\b', _replace_ident, val)

def init_type_sets(core_data: dict, studio_data: dict) -> None:
    FMOD_HANDLE_TYPES.clear()
    COLLIDING_CORE_STUDIO_TYPES.clear()

    all_structs = set(core_data.get('structs', {}).keys()) | set(studio_data.get('structs', {}).keys())
    all_raw_handles = [h for h in (core_data.get('handles', []) + studio_data.get('handles', [])) if h not in all_structs]
    for h in all_raw_handles:
        FMOD_HANDLE_TYPES.add(h)
        FMOD_HANDLE_TYPES.add(pascal_case(h))
    for c_name in list(core_data.get('classes', {}).keys()) + list(studio_data.get('classes', {}).keys()):
        FMOD_HANDLE_TYPES.add(c_name)
        FMOD_HANDLE_TYPES.add(pascal_case(c_name))

    def _get_cs_types(data: dict) -> set[str]:
        types = set()
        for h in data.get('handles', []):
            if h not in all_structs:
                types.add(pascal_case(h))
        for e in data.get('enums', {}):
            types.add(pascal_case(e))
        for s in data.get('structs', {}):
            types.add(pascal_case(s))
        for tu in data.get('typedef_uints', []):
            if get_matching_defines(tu, data):
                types.add(pascal_case(tu))
        for cb in data.get('callbacks', {}):
            types.add(pascal_case(cb))
        for c in data.get('classes', {}):
            types.add(pascal_case(c))
        return types

    COLLIDING_CORE_STUDIO_TYPES.update(_get_cs_types(core_data) & _get_cs_types(studio_data))


def map_c_type(c_type: str, callbacks: dict | None = None, is_studio: bool = False, type_map: dict | None = None) -> str:
    """Translate C types to their corresponding C# representation."""
    t = re.sub(r'\bconst\b', '', c_type).strip()
    t = re.sub(r'^(enum|struct)\s+', '', t).strip()
    t = re.sub(r'\s*\*\s*', '*', re.sub(r'\s+', ' ', t)).strip()

    stars = "*" * (len(t) - len(t.rstrip("*")))
    t = t.rstrip("*").strip()

    t_clean = t
    if "::" in t_clean:
        t_clean = t_clean.split("::")[-1]
    if t_clean in FMOD_HANDLE_TYPES and stars.endswith("*"):
        stars = stars[:-1]

    if callbacks and t in callbacks:
        if not stars:
            alias = pascal_case(t)
            if is_studio and alias in COLLIDING_CORE_STUDIO_TYPES and t.startswith("FMOD_") and not t.startswith("FMOD_STUDIO_"):
                return f"Core{alias}"
            return alias
        cb = callbacks[t]
        param_types = [map_c_type(p['type'], callbacks, is_studio=is_studio, type_map=type_map) for p in cb['params']]
        ret = map_c_type(cb['return_type'], callbacks, is_studio=is_studio, type_map=type_map)
        return f"delegate* unmanaged[Cdecl]<{', '.join(param_types + [ret])}>{stars}"

    active_type_map = type_map if type_map is not None else TYPE_MAP
    base = active_type_map.get(t) or pascal_case(t)
    if is_studio and base in COLLIDING_CORE_STUDIO_TYPES and t.startswith("FMOD_") and not t.startswith("FMOD_STUDIO_"):
        base = "Fmod." + base
    return base + stars


def map_cpp_type(cpp_type: str, callbacks: dict | None = None, is_studio: bool = False, type_map: dict | None = None) -> str:
    """Translate C++ namespace-qualified types to their corresponding C# representation."""
    t = re.sub(r'\b(const|struct|enum|class)\b', '', cpp_type).strip()
    is_core = t.startswith("FMOD::") and not t.startswith("FMOD::Studio::")
    t = t.removeprefix("FMOD::Studio::").removeprefix("FMOD::")
    res = map_c_type(t, callbacks, is_studio=is_studio, type_map=type_map)
    if is_core and is_studio and not res.startswith("Fmod.") and res.replace("*", "").strip() in COLLIDING_CORE_STUDIO_TYPES:
        res = "Fmod." + res
    return res


def expand_callback_to_fnptr(
    cb_name: str,
    callbacks: dict,
    is_studio: bool,
    studio_cs_names: set[str],
    type_map: dict,
    visited: set[str] | None = None
) -> str:
    """Recursively expand a callback to an inline delegate* unmanaged[Cdecl]<...> function pointer."""
    current_visited = set(visited) if visited is not None else set()
    if cb_name in current_visited or cb_name not in callbacks: return "void*"
    next_visited = current_visited | {cb_name}
    cb = callbacks[cb_name]

    def _conv(raw_type: str) -> str:
        t_norm = re.sub(r'\b(const|struct|enum|class)\b', '', raw_type).strip()
        stars = '*' * (len(t_norm) - len(t_norm.rstrip('*')))
        t = t_norm.rstrip('*').strip()
        if t in callbacks:
            return f"{expand_callback_to_fnptr(t, callbacks, is_studio, studio_cs_names, type_map, next_visited)}{stars}"
        cs = map_c_type(raw_type, callbacks=None, is_studio=is_studio, type_map=type_map)
        return qualify_type_for_alias(cs, is_studio, studio_cs_names)

    pts = [_conv(p['type']) for p in cb['params']]
    ret_type = _conv(cb['return_type'])
    return f"delegate* unmanaged[Cdecl]<{', '.join(pts + [ret_type])}>"


def format_callback_alias(
    cb_name: str,
    cb: dict,
    effective_callbacks: dict,
    is_studio: bool,
    studio_cs_names: set[str],
    type_map: dict,
    alias_override: str | None = None
) -> str:
    """Generate using type alias for an unmanaged function pointer callback."""
    alias = alias_override or pascal_case(cb_name)
    fnptr = expand_callback_to_fnptr(cb_name, effective_callbacks, is_studio, studio_cs_names, type_map)
    return f"using unsafe {alias} = {fnptr};"

def generate_cpp_method(
    class_name: str,
    method: dict,
    parsed_data: dict,
    is_studio: bool,
    effective_callbacks: dict | None = None,
    type_map: dict | None = None
) -> list[str] | None:
    """Generate C# wrapper methods for FMOD C++ objects that redirect calls to flat P/Invokes."""
    if class_name == "ChannelControl" and method['is_static']: return None
    method_name = pascal_case(method['name'])
    funcs = parsed_data['functions_by_name']
    chan_func = None
    group_func = None
    if class_name == "ChannelControl":
        chan_func = funcs.get(f"fmod_channel_{method_name}".lower())
        group_func = funcs.get(f"fmod_channelgroup_{method_name}".lower())
        flat_func = chan_func or group_func
    else:
        prefix = f"FMOD_Studio_{class_name}_" if is_studio else f"FMOD_{class_name}_"
        flat_func = funcs.get(f"{prefix}{method_name}".lower())
    if not flat_func: return None
        
    params_decl = []
    call_args = []
    pre_call_lines = []
    post_call_lines = []
    callbacks = effective_callbacks if effective_callbacks is not None else parsed_data.get('callbacks', {})
    
    if not method['is_static']:
        call_args.append("this")
        
    flat_params = flat_func.get('params', [])
    if len(method['params']) + (0 if method['is_static'] else 1) != len(flat_params): return None

    for idx, p in enumerate(method['params']):
        p_name = format_param(p['name'])
        p_type = p['type']
        cs_type = map_cpp_type(p_type, callbacks, is_studio=is_studio, type_map=type_map)

        flat_idx = idx if method['is_static'] else idx + 1
        flat_p_type = flat_params[flat_idx]['type'].strip() if flat_idx < len(flat_params) else ""
        flat_p_type_norm = re.sub(r'\bconst\b', '', flat_p_type).strip()

        default_val = p.get('default')
        if default_val == "null" and not cs_type.endswith("*") and cs_type != "string":
            default_val = "default"
        p_default = f" = {default_val}" if default_val is not None else ""
        p_type_norm = re.sub(r'\bconst\b', '', p_type).strip()

        if p_type_norm == "bool *":
            params_decl.append(f"bool* {p_name}{p_default}")
            if flat_p_type_norm == "bool *":
                call_args.append(p_name)
            else:
                temp_var = f"fmod_{p_name}"
                pre_call_lines.append(f"            int {temp_var} = default;")
                call_args.append(f"&{temp_var}")
                post_call_lines.append(f"            if ({p_name} != null) *{p_name} = {temp_var} != 0;")
        elif p_type_norm == "bool":
            params_decl.append(f"bool {p_name}{p_default}")
            if flat_p_type_norm == "bool":
                call_args.append(p_name)
            else:
                call_args.append(f"{p_name} ? 1 : 0")
        else:
            params_decl.append(f"{cs_type} {p_name}{p_default}")
            call_args.append(p_name)

    if class_name == "ChannelControl" and chan_func and group_func:
        params_decl.append("ChannelControlType controlType = ChannelControlType.Channel")

    modifier = "public static" if method['is_static'] else "public"
    ret_type = map_cpp_type(method['return_type'], callbacks, is_studio=is_studio, type_map=type_map)
    
    lines = format_comment(method['comment'], "        ")
            
    lines += [
        f"        {modifier} {ret_type} {method_name}({', '.join(params_decl)})",
        "        {"
    ]
    lines.extend(pre_call_lines)
        
    if class_name == "ChannelControl":
        extra_args = call_args[1:]
        def fmt_call(func, first_arg):
            call = f"{pascal_case(func['name'])}({', '.join([first_arg] + extra_args)})"
            return f"{call} != 0" if ret_type == "bool" and func.get('return_type', '').strip() != "bool" else call

        c_call = fmt_call(chan_func, "new Channel(Handle)") if chan_func else None
        g_call = fmt_call(group_func, "new ChannelGroup(Handle)") if group_func else None

        if c_call and g_call:
            call_expr = f"controlType == ChannelControlType.ChannelGroup ? {g_call} : {c_call}"
        else:
            call_expr = c_call or g_call
    else:
        pinvoke_name = pascal_case(flat_func['name'])
        call_expr = f"{pinvoke_name}({', '.join(call_args)})"
        if ret_type == "bool" and flat_func.get('return_type', '').strip() != "bool":
            call_expr = f"{call_expr} != 0"
    
    if ret_type == "void":
        lines += [f"            {call_expr};", *post_call_lines]
    else:
        if post_call_lines:
            lines += [f"            var result = {call_expr};", *post_call_lines, "            return result;"]
        else:
            lines.append(f"            return {call_expr};")
            
    lines.append("        }")
    return lines

# shims to support both 2.03 and 2.04

_DSP_COMPAT_204_NEWER = """
        // Backward compatibility with FMOD < 2.04
        public Result SetChannelFormat(ChannelMask channelMask, int numChannels, SpeakerMode sourceSpeakerMode) {
            return SetInputChannelFormat(numChannels, sourceSpeakerMode);
        }

        public Result GetChannelFormat(ChannelMask *channelMask, int *numChannels, SpeakerMode *sourceSpeakerMode) {
            if (channelMask != null) *channelMask = ChannelMask.Stereo;
            return GetInputChannelFormat(numChannels, sourceSpeakerMode);
        }

        public Result GetOutputChannelFormat(ChannelMask inMask, int inChannels, SpeakerMode inSpeakerMode,
                                             ChannelMask *outMask, int *outChannels, SpeakerMode *outSpeakerMode) {
            if (outMask != null) *outMask = ChannelMask.Stereo;
            return GetOutputChannelFormat(inChannels, inSpeakerMode, outChannels, outSpeakerMode);
        }

        public Result GetInfo(sbyte *name, uint *version, int *channels, int *configWidth, int *configHeight) {
            if (configWidth != null) *configWidth = 0;
            if (configHeight != null) *configHeight = 0;
            DspMode mode;
            return GetInfo(name, version, channels, &mode);
        }

        public Result ShowConfigDialog(void *hwnd, bool show) {
            return Result.ErrUnsupported;
        }"""

_DSP_COMPAT_204_OLDER = """
        // Forward compatibility with FMOD >= 2.04
        public Result SetInputChannelFormat(int inChannels, SpeakerMode inMode) {
            return SetChannelFormat(ChannelMask.Stereo, inChannels, inMode);
        }

        public Result GetInputChannelFormat(int *inChannels, SpeakerMode *inMode) {
            ChannelMask mask;
            return GetChannelFormat(&mask, inChannels, inMode);
        }

        public Result GetOutputChannelFormat(int inChannels, SpeakerMode inMode, int *outChannels, SpeakerMode *outMode) {
            ChannelMask outMask;
            return GetOutputChannelFormat(ChannelMask.Stereo, inChannels, inMode, &outMask, outChannels, outMode);
        }"""

_EVENT_DESC_COMPAT = """
        // Forward compatibility with FMOD >= 2.04
        public Result GetMinMaxDistance(float *min, float *max, bool includeOverrides) {
            return GetMinMaxDistance(min, max);
        }"""

_CHANNEL_CONTROL_OPS = """
        public static implicit operator ChannelControl(Channel channel) => new ChannelControl(channel.Handle);
        public static implicit operator ChannelControl(ChannelGroup group) => new ChannelControl(group.Handle);
        public static implicit operator Channel(ChannelControl control) => new Channel(control.Handle);
        public static implicit operator ChannelGroup(ChannelControl control) => new ChannelGroup(control.Handle);"""


def _format_define_const(clean_val: str, dname_types: dict[str, str]) -> tuple[str, str]:
    """Return (cs_type, formatted_value) for a C #define constant."""
    if '"' in clean_val: return "string", clean_val
    if "0x" in clean_val.lower():
        is_64 = any(len(h.lstrip("0") or "0") > 8 for h in re.findall(r'0x([0-9a-fA-F]+)', clean_val))
        c_type = "ulong" if is_64 else "uint"
        if is_64:
            clean_val = re.sub(
                r'\b(0x[0-9a-fA-F]+)(?![uUlL])\b',
                lambda m: m.group(1) + 'UL' if len(m.group(1)[2:].lstrip('0') or '0') > 8 else m.group(1),
                clean_val
            )
    elif "." in clean_val and "f" in clean_val.lower():
        c_type = "float"
    else:
        c_type = next(
            (dname_types[k] for k in sorted(dname_types, key=len, reverse=True) if re.search(rf'\b{re.escape(k)}\b', clean_val)),
            "int"
        )

    if c_type == "float" and "." in clean_val and not clean_val.lower().endswith("f"):
        clean_val += "f"
    elif clean_val.startswith("~") and c_type in ("uint", "ulong"):
        clean_val = f"unchecked(({c_type})({clean_val}))"
    return c_type, clean_val


def generate_bindings(
    parsed_data: dict,
    is_studio: bool,
    error_strings: dict[str, str] | None = None,
    extra_callbacks: dict[str, dict] | None = None,
    type_map: dict | None = None
) -> str:
    if not FMOD_HANDLE_TYPES:
        init_type_sets(parsed_data, parsed_data)
    active_type_map = dict(type_map if type_map is not None else TYPE_MAP)
    effective_callbacks = dict(parsed_data.get('callbacks', {}))
    if extra_callbacks:
        effective_callbacks.update(extra_callbacks)

    enums_to_generate = {
        tuint for tuint in parsed_data['typedef_uints']
        if get_matching_defines(tuint, parsed_data)
    }

    enum_member_map: dict[str, str] = {}
    for tuint in parsed_data.get('typedef_uints', []):
        if tuint not in enums_to_generate: continue
        cs_enum_name = pascal_case(tuint)
        mdefines = get_matching_defines(tuint, parsed_data)
        c_pfx = get_common_prefix([md[0] for md in mdefines])
        for dname, _ in mdefines:
            enum_member_map[dname] = f"{cs_enum_name}.{format_enum_member(dname, c_pfx)}"

    typedef_types = parsed_data['typedef_uint_types']
    for tuint in parsed_data.get('typedef_uints', []):
        if tuint not in enums_to_generate:
            raw_type = typedef_types.get(tuint, "uint")
            active_type_map[tuint] = map_c_type(raw_type, effective_callbacks, is_studio=is_studio, type_map=active_type_map)

    for alias, csharp_type in parsed_data.get('typedef_aliases', {}).items():
        if alias not in enums_to_generate:
            cleaned_target = csharp_type.strip()
            for kw in ("enum ", "struct "):
                if cleaned_target.startswith(kw):
                    cleaned_target = cleaned_target[len(kw):].strip()
            if cleaned_target != alias:
                active_type_map[alias] = map_c_type(cleaned_target, effective_callbacks, is_studio=is_studio, type_map=active_type_map)

    body_lines = []
    
    used_defines = set()
    dname_types = {}
    
    for tuint in parsed_data['typedef_uints']:
        if tuint not in enums_to_generate: continue
        for dname, _ in get_matching_defines(tuint, parsed_data):
            used_defines.add(dname)

    for decl in parsed_data.get('declarations', []):
        kind = decl['kind']
        
        match kind:
            case 'define':
                dname, dval = decl['data']
                if dname in used_defines or "(" in dname:
                    continue
                cs_dname = pascal_case(dname)
                clean_val = format_macro_expr(dval, parsed_data, "", set(), enum_member_map=enum_member_map)
                body_lines.extend(format_comment(decl.get('comment'), "    "))
                if clean_val.startswith("{") and clean_val.endswith("}"):
                    items = [i.strip() for i in clean_val[1:-1].strip().split(',')]
                    inner = ", ".join(
                        (i + "f" if "." in i and not i.endswith(("f", "F")) else i) for i in items
                    )
                    body_lines.append(f"    public static readonly float[] {cs_dname} = [ {inner} ];")
                else:
                    const_type, clean_val = _format_define_const(clean_val, dname_types)
                    dname_types[cs_dname] = const_type
                    body_lines.append(f"    public const {const_type} {cs_dname} = {clean_val};")

            case 'handle':
                handle = decl['name']
                if handle in parsed_data['structs']: continue
                cs_handle_name = pascal_case(handle)
                body_lines.extend(format_comment(decl.get('comment'), "    "))

                body_lines.append(f"""\
    public readonly unsafe partial struct {cs_handle_name} : IEquatable<{cs_handle_name}>
    {{
        public readonly void* Handle;
        public {cs_handle_name}(void* handle) => Handle = handle;
        public bool Equals({cs_handle_name} other) => Handle == other.Handle;
        public override bool Equals(object? obj) => obj is {cs_handle_name} other && Equals(other);
        public override int GetHashCode() => ((IntPtr)Handle).GetHashCode();
        public static bool operator ==({cs_handle_name} left, {cs_handle_name} right) => left.Handle == right.Handle;
        public static bool operator !=({cs_handle_name} left, {cs_handle_name} right) => left.Handle != right.Handle;""")
                
                classes = parsed_data['classes_by_name']
                if cls := classes.get(cs_handle_name.lower()):
                    methods = list(cls['methods'])
                    for base_name in cls.get('bases', []):
                        if base_cls := classes.get(base_name.lower()):
                            methods.extend(base_cls['methods'])
                    for m in methods:
                        m_lines = generate_cpp_method(cs_handle_name, m, parsed_data, is_studio, effective_callbacks=effective_callbacks, type_map=active_type_map)
                        if m_lines:
                            body_lines.append("")
                            body_lines.extend(m_lines)
                
                if cs_handle_name == "Dsp":
                    is_204_or_newer = "fmod_dsp_setinputchannelformat" in parsed_data.get('functions_by_name', {})
                    body_lines.append(_DSP_COMPAT_204_NEWER if is_204_or_newer else _DSP_COMPAT_204_OLDER)

                if cs_handle_name == "EventDescription":
                    func_get_min_max = parsed_data.get('functions_by_name', {}).get('fmod_studio_eventdescription_getminmaxdistance')
                    if func_get_min_max and len(func_get_min_max.get('params', [])) <= 3:
                        body_lines.append(_EVENT_DESC_COMPAT)

                if cs_handle_name == "ChannelControl":
                    body_lines.append(_CHANNEL_CONTROL_OPS)
                    
                body_lines += ["    }", ""]

            case 'enum':
                enum_name, fields = decl['data']
                cs_enum_name = pascal_case(enum_name)
                body_lines.extend(format_comment(decl.get('comment'), "    "))

                f_names = [f[0] for f in fields]
                prefix = get_common_prefix(f_names)
                body_lines.append(f"    public enum {cs_enum_name} : int")
                body_lines.append("    {")
                for fname, fval in fields:
                    cs_fname = format_enum_member(fname, prefix)

                    suffix = f" = {fval}," if fval is not None else ","
                    body_lines += [f"        {cs_fname}{suffix}", ""]
                body_lines += ["    }", ""]

            case 'typedef_uint':
                tuint = decl['name']
                if tuint not in enums_to_generate:
                    continue
                cs_enum_name = pascal_case(tuint)
                matching_defines = get_matching_defines(tuint, parsed_data)
                if matching_defines:
                    body_lines.extend(format_comment(decl.get('comment'), "    "))

                    raw_type = decl['data'][1]
                    underlying_csharp = map_c_type(raw_type, effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                    is_flags = any(w in tuint.upper() for w in ("FLAGS", "MASK", "MODE", "AFFINITY", "MEMORY_TYPE", "CALLBACK_TYPE", "DRIVER_STATE", "TIMEUNIT"))
                    if is_flags:
                        body_lines.append("    [Flags]")
                    body_lines += [
                        f"    public enum {cs_enum_name} : {underlying_csharp}",
                        "    {"
                    ]
                    d_names = [md[0] for md in matching_defines]
                    c_prefix = get_common_prefix(d_names)
                    md_name_set = set(d_names)
                    for dname, dval in matching_defines:
                        cs_dname = format_enum_member(dname, c_prefix)
                        clean_val = format_macro_expr(dval, parsed_data, c_prefix, md_name_set, enum_member_map=enum_member_map)
                        if underlying_csharp in ("uint", "ulong", "ushort", "byte"):
                            if clean_val.startswith("~") or clean_val.startswith("-"):
                                clean_val = f"unchecked(({underlying_csharp})({clean_val}))"
                        if comm := format_comment(parsed_data['define_comments'].get(dname), "        ", pad=False):
                            body_lines.extend(comm)
                        body_lines += [f"        {cs_dname} = {clean_val},", ""]
                    body_lines += ["    }", ""]

            case 'struct':
                struct_name, fields = decl['data']
                cs_struct_name = pascal_case(struct_name)
                body_lines.extend(format_comment(decl.get('comment'), "    "))

                def emit_container(name: str, fields: list[dict], kind: str = 'struct', indent: str = "    ") -> list[str]:
                    is_union = kind == 'union'
                    layout = "[StructLayout(LayoutKind.Explicit)]" if is_union else "[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]"
                    partial = "unsafe partial " if indent == "    " else ""
                    lines = [f"{indent}{layout}", f"{indent}public {partial}struct {name}", f"{indent}{{"]
                    f_ind = indent + "    "
                    for idx, f in enumerate(fields):
                        if idx > 0 and not is_union:
                            lines.append("")
                        f_kind = f.get('kind', 'field')
                        if f_kind in ('union', 'struct'):
                            raw_n = f.get('name')
                            sfx = "Union" if (f_kind == 'union' and (not raw_n or raw_n == 'union_value')) else pascal_case(raw_n)
                            sub_name = f"{name}{sfx}"
                            lines.extend(emit_container(sub_name, f.get('fields', []), f_kind, f_ind))
                            lines += ["", f"{f_ind}public {sub_name} {sfx};"]
                        else:
                            f_type = map_c_type(f['type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                            f_name = pascal_case(f['name'])
                            if is_union:
                                lines.append(f"{f_ind}[FieldOffset(0)]")
                            if arr := f.get('array_size'):
                                sz = resolve_constant(arr, parsed_data['defines'])
                                if f_type in FIXED_BUFFER_PRIMITIVES:
                                    lines.append(f"{f_ind}public fixed {f_type} {f_name}[{sz}];")
                                else:
                                    lines.append(f"{f_ind}// Array of {sz} elements")
                                    for i in range(sz):
                                        lines.append(f"{f_ind}public {f_type} {f_name}_{i};")
                            else:
                                lines.append(f"{f_ind}public {f_type} {f_name};")
                    lines.append(f"{indent}}}")
                    return lines

                body_lines.extend(emit_container(cs_struct_name, fields))
                body_lines.append("")

            case 'function':
                func = decl['data']
                c_name = func['name']
                csharp_func_name = pascal_case(c_name)
                ret_type = map_c_type(func['return_type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                params_list = []
                for p in func['params']:
                    p_name = format_param(p['name'])
                    if p['type'].strip() == "bool":
                        params_list.append(f"[MarshalAs(UnmanagedType.I1)] bool {p_name}")
                    else:
                        p_type_cs = map_c_type(p['type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                        params_list.append(f"{p_type_cs} {p_name}")
                params_str = ", ".join(params_list)
                entry_point = get_entry_point(c_name, is_studio)
                
                comment_lines = format_comment(decl.get('comment'), "    ")
                if comment_lines:
                    body_lines.extend(comment_lines)
                ret_type_decl = "[return: MarshalAs(UnmanagedType.I1)] bool" if func['return_type'].strip() == "bool" else ret_type
                body_lines += [
                    f'    [LibraryImport(DllName, EntryPoint = "{entry_point}")]',
                    '    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]',
                    f"    internal static partial {ret_type_decl} {csharp_func_name}({params_str});",
                    ""
                ]

    if not is_studio and error_strings:
        cases = "\n".join(
            f'            Result.{format_enum_member(code, "FMOD_")} => "{text}",'
            for code, text in error_strings.items()
        )
        body_lines.append(f"""\
    /// <summary>
    ///     Helper method to return the English explanation of FMOD error codes.
    /// </summary>
    public static string ErrorString(Result errcode)
    {{
        return errcode switch
        {{
{cases}
            _ => $"Unknown error ({{errcode}})"
        }};
    }}""")
        body_lines.append("")

    # Flatten multi-line strings and collapse consecutive blank lines
    cleaned_body = []
    for line in (sub for raw in body_lines for sub in raw.split('\n')):
        if line == "" and cleaned_body and cleaned_body[-1] == "":
            continue
        cleaned_body.append(line)

    alias_lines = []
    used_cb_names = set(parsed_data.get('callbacks', {}).keys())
    studio_cs_names = set()

    if is_studio:
        studio_type_names = (
            set(parsed_data.get('handles', []))
            | set(parsed_data.get('enums', {}).keys())
            | set(parsed_data.get('structs', {}).keys())
            | enums_to_generate
        )
        studio_cs_names = {pascal_case(t) for t in studio_type_names}

        def _extract_cb(raw_type: str) -> str:
            t = re.sub(r'\b(const|struct|enum|class)\b|[* ]', '', raw_type)
            return t if t in effective_callbacks else ""

        def _scan_fields(fields: list[dict]) -> None:
            for f in fields:
                if f.get('kind') in ('union', 'struct'):
                    _scan_fields(f.get('fields', []))
                elif cb := _extract_cb(f.get('type', '')):
                    used_cb_names.add(cb)

        for s_fields in parsed_data.get('structs', {}).values():
            _scan_fields(s_fields)
        for fn in parsed_data.get('functions', []):
            used_cb_names.update(filter(None, (_extract_cb(p['type']) for p in fn.get('params', []))))
        for cls in parsed_data.get('classes', {}).values():
            for m in cls.get('methods', []):
                used_cb_names.update(filter(None, (_extract_cb(p['type']) for p in m.get('params', []))))

        # BFS for transitive callbacks
        queue = list(used_cb_names)
        while queue:
            cb_def = effective_callbacks.get(queue.pop(), {})
            types_to_check = [p.get('type', '') for p in cb_def.get('params', [])] + [cb_def.get('return_type', '')]
            for raw_t in types_to_check:
                if (cb := _extract_cb(raw_t)) and cb not in used_cb_names:
                    used_cb_names.add(cb)
                    queue.append(cb)

        cb_keys = sorted(used_cb_names)
    else:
        cb_keys = list(parsed_data.get('callbacks', {}).keys())

    emitted_aliases = set()
    for cb_name in cb_keys:
        if cb_name in effective_callbacks:
            alias = pascal_case(cb_name)
            if is_studio and alias in COLLIDING_CORE_STUDIO_TYPES and cb_name.startswith("FMOD_") and not cb_name.startswith("FMOD_STUDIO_"):
                alias = f"Core{alias}"
            if alias in emitted_aliases: continue
            emitted_aliases.add(alias)
            alias_lines.append(format_callback_alias(
                cb_name, effective_callbacks[cb_name], effective_callbacks,
                is_studio=is_studio, studio_cs_names=studio_cs_names, type_map=active_type_map,
                alias_override=alias
            ))

    header = [
        "// <auto-generated />",
        "#nullable enable",
        "using System;",
        "using System.Runtime.InteropServices;",
        "using System.Runtime.CompilerServices;",
        "",
        "namespace Addons.FmodGD.Interop;",
        "",
        *alias_lines,
        *([""] if alias_lines else []),
    ]

    dll_name = "fmodstudio" if is_studio else "fmod"
    ind = "    " if is_studio else ""
    body = [
        "public static unsafe partial class Fmod",
        "{",
        *(["    public static unsafe partial class Studio", "    {"] if is_studio else []),
        "#if GODOT_IOS || IOS",
        f'{ind}    public const string DllName = "__Internal";',
        "#else",
        f'{ind}    public const string DllName = "{dll_name}";',
        "#endif",
        "",
        *(f"{ind}{line}" if line else "" for line in cleaned_body),
        *(["    }", "}"] if is_studio else ["}"]),
    ]

    return "\n".join(header + body)

def get_entry_point(c_name: str, is_studio: bool) -> str:
    if not is_studio and c_name.startswith("FMOD_"): return "FMOD5_" + c_name[5:]
    return c_name

def _create_clang_index() -> clang.cindex.Index:
    """Ensure libclang shared library is located and loaded across Windows, macOS, and Linux."""
    if clang.cindex.Config.loaded:
        return clang.cindex.Index.create()
    try:
        return clang.cindex.Index.create()
    except clang.cindex.LibclangError: pass

    candidates = []
    if lib_from_ctypes := (ctypes.util.find_library("clang") or ctypes.util.find_library("libclang")):
        candidates.append(lib_from_ctypes)
    if llvm_path := os.environ.get("LLVM_PATH"):
        candidates.extend(glob.glob(os.path.join(llvm_path, "bin", "libclang.*")))
        candidates.extend(glob.glob(os.path.join(llvm_path, "lib", "libclang.*")))

    patterns = [
        "C:/Program Files/LLVM/bin/libclang.dll",
        "C:/Program Files (x86)/LLVM/bin/libclang.dll",
        "/usr/lib/llvm-*/lib/libclang.so*",
        "/usr/lib/x86_64-linux-gnu/libclang-*.so*",
        "/usr/lib64/libclang.so*",
        "/usr/lib/libclang.so*",
        "/opt/homebrew/opt/llvm/lib/libclang.dylib",
        "/usr/local/opt/llvm/lib/libclang.dylib",
    ]
    for pattern in patterns:
        candidates.extend(sorted(glob.glob(pattern), reverse=True))

    for path in candidates:
        try:
            clang.cindex.Config.set_library_file(path)
            return clang.cindex.Index.create()
        except Exception: continue
    raise RuntimeError("Could not locate libclang. Install it via `pip install libclang` or set LLVM_PATH.")

def _is_function_like_macro(node: clang.cindex.Cursor) -> bool:
    tokens = list(node.get_tokens())
    return (
        len(tokens) > 1
        and tokens[1].spelling == "("
        and tokens[0].extent.end.offset == tokens[1].extent.start.offset
    )

class ClangParser:
    def __init__(self, core_dir: str, studio_dir: str):
        self.core_dir = Path(core_dir).resolve()
        self.studio_dir = Path(studio_dir).resolve()
        self.index = _create_clang_index()
        self._dir_cache: dict[tuple[str, Path], bool] = {}

    def is_file_in_dir(self, filepath: str | None, directory: Path) -> bool:
        if not filepath: return False
        cache_key = (filepath, directory)
        if cache_key not in self._dir_cache:
            self._dir_cache[cache_key] = Path(filepath).resolve().is_relative_to(directory)
        return self._dir_cache[cache_key]

    def parse_header_tu(self, header_path: str, inc_dirs: list[str]) -> clang.cindex.TranslationUnit:
        args = ["-x", "c++", "-fparse-all-comments", "-Wno-pragma-once-outside-header"] + [f"-I{d}" for d in inc_dirs]
        tu = self.index.parse(
            header_path, args=args,
            options=clang.cindex.TranslationUnit.PARSE_DETAILED_PROCESSING_RECORD
            | clang.cindex.TranslationUnit.PARSE_SKIP_FUNCTION_BODIES
        )
        for diag in tu.diagnostics:
            if diag.severity >= clang.cindex.Diagnostic.Warning:
                print(f"[CLANG DIAGNOSTIC] {diag.location.file}:{diag.location.line}:{diag.location.column} - {diag.spelling}")
        return tu

    def get_macro_value(self, node: clang.cindex.Cursor) -> str | None:
        if _is_function_like_macro(node): return None
        tokens = list(node.get_tokens())
        if len(tokens) > 1: return " ".join(t.spelling for t in tokens[1:])
        return ""

    def parse_struct_fields(self, node: clang.cindex.Cursor) -> list[dict]:
        fields, seen = [], set()
        for child in node.get_children():
            if child.kind in (clang.cindex.CursorKind.UNION_DECL, clang.cindex.CursorKind.STRUCT_DECL):
                if child.is_anonymous() or not child.spelling:
                    seen.add(child.canonical)
                    sub = self.parse_struct_fields(child)
                    if child.kind == clang.cindex.CursorKind.UNION_DECL:
                        fields.append({'kind': 'union', 'name': 'union_value', 'fields': sub})
                    else:
                        fields.extend(sub)
            elif child.kind == clang.cindex.CursorKind.FIELD_DECL:
                decl = child.type.get_canonical().get_declaration()
                if decl and decl.canonical in seen:
                    continue
                if decl and decl.kind in (clang.cindex.CursorKind.UNION_DECL, clang.cindex.CursorKind.STRUCT_DECL):
                    if decl.semantic_parent == node:
                        seen.add(decl.canonical)
                        sub = self.parse_struct_fields(decl)
                        is_anon = child.is_anonymous() or decl.is_anonymous()
                        if decl.kind == clang.cindex.CursorKind.UNION_DECL:
                            fields.append({'kind': 'union', 'name': 'union_value' if is_anon else child.spelling, 'fields': sub})
                        elif is_anon:
                            fields.extend(sub)
                        else:
                            fields.append({'kind': 'struct', 'name': child.spelling, 'fields': sub})
                        continue

                t, count = child.type, 1
                while t.kind == clang.cindex.TypeKind.CONSTANTARRAY:
                    count *= t.element_count
                    t = t.get_array_element_type()
                fields.append({
                    'kind': 'field', 'name': child.spelling, 'type': t.spelling,
                    'array_size': str(count) if child.type.kind == clang.cindex.TypeKind.CONSTANTARRAY else None
                })
        return fields

    def extract_data(self, tu: clang.cindex.TranslationUnit, target_dir: Path) -> dict:
        data = {
            'handles': [], 'typedef_uints': [], 'defines': {}, 'enums': {},
            'structs': {}, 'callbacks': {}, 'functions': [], 'classes': {},
            'typedef_aliases': {}, 'declarations': []
        }
        seen_decls = set()
        ast_entries: list[tuple[clang.cindex.CursorKind, str, str, int, clang.cindex.Cursor]] = []
        CONTAINERS = {
            clang.cindex.CursorKind.TRANSLATION_UNIT, clang.cindex.CursorKind.NAMESPACE,
            clang.cindex.CursorKind.LINKAGE_SPEC, clang.cindex.CursorKind.UNEXPOSED_DECL
        }

        def visit(node: clang.cindex.Cursor) -> None:
            filepath = node.location.file.name if node.location.file else None
            is_target = filepath and self.is_file_in_dir(filepath, target_dir)
            kind, name = node.kind, node.spelling
            decl_key = (kind, name)

            if not is_target and kind not in CONTAINERS: return
            if is_target and node.location.line and kind not in CONTAINERS:
                ast_entries.append((kind, name, filepath, node.location.line, node))

            def add_decl(kind_str: str, n: str, d_val, comment: str | None) -> None:
                seen_decls.add((kind, n))
                data['declarations'].append({'kind': kind_str, 'name': n, 'data': d_val, 'comment': comment})

            def record_struct(n: str, struct_node: clang.cindex.Cursor, comment: str | None) -> None:
                if n and n not in data['structs'] and (kind, n) not in seen_decls:
                    flds = self.parse_struct_fields(struct_node)
                    data['structs'][n] = flds
                    add_decl('struct', n, (n, flds), comment)

            if is_target and name and decl_key not in seen_decls:
                match kind:
                    case clang.cindex.CursorKind.MACRO_DEFINITION:
                        if (name.startswith("FMOD_") or name.startswith("FMOD_STUDIO_")) and \
                           not name.endswith("_H") and name not in ("F_API", "F_CALL", "F_EXPORT"):
                            if val := self.get_macro_value(node):
                                data['defines'][name] = val
                                add_decl('define', name, (name, val), node.raw_comment)

                    case clang.cindex.CursorKind.ENUM_DECL:
                        fields = [
                            (c.spelling, str(c.enum_value))
                            for c in node.get_children() if c.kind == clang.cindex.CursorKind.ENUM_CONSTANT_DECL
                        ]
                        data['enums'][name] = fields
                        add_decl('enum', name, (name, fields), node.raw_comment)

                    case clang.cindex.CursorKind.STRUCT_DECL:
                        if any(c.kind == clang.cindex.CursorKind.FIELD_DECL for c in node.get_children()):
                            record_struct(name, node, node.raw_comment)

                    case clang.cindex.CursorKind.TYPEDEF_DECL:
                        underlying = node.underlying_typedef_type
                        canonical = underlying.get_canonical()
                        if canonical.kind == clang.cindex.TypeKind.POINTER and canonical.get_pointee().kind == clang.cindex.TypeKind.FUNCTIONPROTO:
                            seen_decls.add(decl_key)
                            pointee = canonical.get_pointee()
                            params = [
                                {'name': c.spelling, 'type': c.type.spelling}
                                for c in node.get_children() if c.kind == clang.cindex.CursorKind.PARM_DECL
                            ] or [{'name': f"param{i}", 'type': t.spelling} for i, t in enumerate(pointee.argument_types())]
                            data['callbacks'][name] = {'name': name, 'return_type': pointee.get_result().spelling, 'params': params}
                        elif canonical.kind == clang.cindex.TypeKind.RECORD:
                            s_decl = canonical.get_declaration()
                            if any(c.kind == clang.cindex.CursorKind.FIELD_DECL for c in s_decl.get_children()):
                                record_struct(name, s_decl, node.raw_comment)
                            elif name.startswith("FMOD_"):
                                data['handles'].append(name)
                                add_decl('handle', name, name, node.raw_comment)
                        elif (
                            canonical.kind in (
                                clang.cindex.TypeKind.UINT, clang.cindex.TypeKind.ULONG, clang.cindex.TypeKind.ULONGLONG,
                                clang.cindex.TypeKind.INT, clang.cindex.TypeKind.LONG, clang.cindex.TypeKind.LONGLONG
                            )
                            or underlying.spelling in ("unsigned int", "int", "long", "long long", "unsigned long", "unsigned long long")
                        ) and name != "FMOD_BOOL":
                            data['typedef_uints'].append(name)
                            add_decl('typedef_uint', name, (name, underlying.spelling), node.raw_comment)
                        elif not name.startswith("FMOD_STUDIO_ID"):
                            seen_decls.add(decl_key)
                            data['typedef_aliases'][name] = underlying.spelling

                    case clang.cindex.CursorKind.FUNCTION_DECL:
                        if name.startswith("FMOD_") or name.startswith("FMOD_Studio_"):
                            f_data = {
                                'name': name, 'return_type': node.result_type.spelling,
                                'params': [{'name': c.spelling, 'type': c.type.spelling} for c in node.get_children() if c.kind == clang.cindex.CursorKind.PARM_DECL]
                            }
                            data['functions'].append(f_data)
                            add_decl('function', name, f_data, node.raw_comment)

                    case clang.cindex.CursorKind.CLASS_DECL:
                        methods, bases = [], []
                        for child in node.get_children():
                            if child.kind == clang.cindex.CursorKind.CXX_METHOD:
                                m_params = []
                                for mc in child.get_children():
                                    if mc.kind == clang.cindex.CursorKind.PARM_DECL:
                                        default_val = None
                                        toks = [t.spelling for t in mc.get_tokens()]
                                        if "=" in toks:
                                            raw_default = " ".join(toks[toks.index("=") + 1:]).strip()
                                            if raw_default in ("false", "true"):
                                                default_val = raw_default
                                            elif "*" in mc.type.spelling and raw_default in ("0", "NULL", "nullptr"):
                                                default_val = "null"
                                            elif re.match(r'^-?\d+(?:\.\d+)?f?$', raw_default):
                                                default_val = raw_default
                                        m_params.append({'name': mc.spelling, 'type': mc.type.spelling, 'default': default_val})
                                has_default = True
                                for p in reversed(m_params):
                                    if p['default'] is None:
                                        has_default = False
                                    elif not has_default:
                                        p['default'] = None
                                methods.append({
                                    'name': child.spelling, 'return_type': child.result_type.spelling,
                                    'params': m_params, 'is_static': child.is_static_method(), 'comment': child.raw_comment
                                })
                            elif child.kind == clang.cindex.CursorKind.CXX_BASE_SPECIFIER:
                                bases.append(child.type.spelling.removeprefix("class ").strip().split("::")[-1])
                        if methods or bases:
                            seen_decls.add(decl_key)
                            data['classes'][name] = {'name': name, 'bases': bases, 'methods': methods, 'comment': node.raw_comment}

            if kind in CONTAINERS:
                for child in node.get_children():
                    visit(child)

        visit(tu.cursor)
        ast_entries.sort(key=lambda x: (x[2], x[3]))
        typedef_uint_grouped_defines: dict[str, list[tuple[str, str]]] = {}
        for idx, (k, n, fp, line, node) in enumerate(ast_entries):
            if k == clang.cindex.CursorKind.TYPEDEF_DECL and n in data['typedef_uints']:
                matched = []
                prefix = _tuint_prefix(n).rstrip("_") + "_"
                for j in range(idx + 1, len(ast_entries)):
                    nk, nn, nfp, nline, nnode = ast_entries[j]
                    if nfp != fp or nk != clang.cindex.CursorKind.MACRO_DEFINITION: break
                    val = data['defines'].get(nn)
                    if val is not None:
                        if n == "FMOD_MODE" or nn.startswith(prefix):
                            matched.append((nn, val))
                if matched:
                    typedef_uint_grouped_defines[n] = matched
        data['typedef_uint_grouped_defines'] = typedef_uint_grouped_defines
        data['functions_by_name'] = {f['name'].lower(): f for f in data['functions']}
        data['classes_by_name'] = {c_name.lower(): c for c_name, c in data['classes'].items()}
        data['define_comments'] = {d['name']: d.get('comment') for d in data['declarations'] if d['kind'] == 'define' and d.get('comment')}
        data['typedef_uint_types'] = {d['name']: d['data'][1] for d in data['declarations'] if d['kind'] == 'typedef_uint'}
        return data

def run_formatter(file_path: Path) -> None:
    """Run dotnet format on file"""
    try:
        workspace_arg = []
        for p in [file_path.parent, *file_path.parents]:
            slns = list(p.glob("*.sln"))
            if slns:
                workspace_arg = [str(slns[0])]
                break
            projs = list(p.glob("*.csproj"))
            if projs:
                workspace_arg = [str(projs[0])]
                break
        cmd = ["dotnet", "format"] + workspace_arg + ["whitespace", "--include", str(file_path)]
        subprocess.run(cmd, check=True, capture_output=True)
    except Exception: pass

def main() -> None:
    parser = argparse.ArgumentParser(description="Generate C# bindings for FMOD from the C++ API")
    parser.add_argument("--core-inc-dir", required=True, help="Path to FMOD Core include directory")
    parser.add_argument("--studio-inc-dir", required=True, help="Path to FMOD Studio include directory")
    parser.add_argument("--output-dir", help="Path to place the generated C# classes (defaults to current dir)")
    parser.add_argument("--no-format", action="store_true", help="Skip running `dotnet format`")
    
    args = parser.parse_args()
    core_inc_dir = args.core_inc_dir
    studio_inc_dir = args.studio_inc_dir

    core_inc_path = Path(core_inc_dir)
    studio_inc_path = Path(studio_inc_dir)
    if not core_inc_path.exists(): parser.error(f"Core include directory not found: {core_inc_path}")
    if not studio_inc_path.exists(): parser.error(f"Studio include directory not found: {studio_inc_path}")

    output_dir = Path(args.output_dir) if args.output_dir else Path(__file__).resolve().parent
    output_dir.mkdir(parents=True, exist_ok=True)
    
    errors_header_path = core_inc_path / "fmod_errors.h"
    print("Parsing error strings from fmod_errors.h...")
    error_strings = parse_error_strings(str(errors_header_path))
    
    clang_parser = ClangParser(core_inc_dir, studio_inc_dir)
    
    def parse_header(name: str, hpp: str, incs: list[str], target_dir: Path) -> dict:
        print(f"Parsing FMOD {name} headers...")
        tu = clang_parser.parse_header_tu(str(target_dir / hpp), incs)
        data = clang_parser.extract_data(tu, target_dir)
        keys = (("handles", "handles"), ("typedef_uints", "flags"), ("defines", "defines"),
                ("enums", "enums"), ("structs", "structs"), ("callbacks", "callbacks"),
                ("functions", "functions"), ("classes", "classes"))
        stats = ", ".join(f"{len(data[k])} {label}" for k, label in keys)
        print(f"Extracted {name}: {stats}")
        return data

    core_data = parse_header("Core", "fmod.hpp", [core_inc_dir], clang_parser.core_dir)
    studio_data = parse_header("Studio", "fmod_studio.hpp", [core_inc_dir, studio_inc_dir], clang_parser.studio_dir)

    # Auto-learn subwords from C++ class methods
    learn_subwords(core_data['classes'])
    learn_subwords(studio_data['classes'])

    init_type_sets(core_data, studio_data)

    def save_bindings(filename: str, is_studio: bool, data: dict, **kw) -> None:
        print(f"Generating {filename}...")
        content = generate_bindings(data, is_studio, **kw) + "\n"
        path = output_dir / filename
        tmp_path = path.with_suffix(f"{path.suffix}.tmp")
        tmp_path.write_text(content, encoding='utf-8', newline='\n')
        tmp_path.replace(path)
        print(f"Saved {filename} to '{path}'")
        if not args.no_format: run_formatter(path)

    save_bindings("Fmod.cs", False, core_data, error_strings=error_strings)
    save_bindings("Fmod.Studio.cs", True, studio_data, extra_callbacks=core_data['callbacks'])
    
    print("Done.")

if __name__ == '__main__': main()
