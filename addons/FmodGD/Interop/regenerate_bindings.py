#!/usr/bin/env python
"""
A tool to translate the C++ API of FMOD into a single C# class. This exists as I personally did not like the C# API FMOD
provides for reasons such as it littering code completion, not following standard naming conventions and the use of
DllImport instead of LibraryImport. Depends on libclang to function.
"""
import argparse
import ast
import ctypes.util
import functools
import glob
import os
from pathlib import Path
import re
import subprocess

import clang.cindex

ACRONYMS = {
    "DSP": "Dsp", "GUID": "Guid", "CPU": "Cpu", "HRTF": "Hrtf",
    "LFE": "Lfe", "PCM": "Pcm", "VCA": "Vca", "ASIO": "Asio",
    "MPEG": "Mpeg", "ADPCM": "Adpcm", "XMA": "Xma", "FADPCM": "Fadpcm",
    "FSB": "Fsb", "MIDI": "Midi", "HTML5": "Html5", "UWP": "Uwp",
    "HTTP": "Http", "EOF": "Eof", "OK": "Ok", "API": "Api",
    "ID": "Id", "3D": "3D", "2D": "2D", "DB": "Db"
}

TYPE_MAP = {
    "void": "void",
    "int": "int",
    "unsigned int": "uint",
    "short": "short",
    "unsigned short": "ushort",
    "char": "sbyte",
    "unsigned char": "byte",
    "float": "float",
    "double": "double",
    "FMOD_BOOL": "int",
    "bool": "bool",
    "size_t": "nuint",
    "unsigned long long": "ulong",
    "long long": "long",
    "unsigned long": "uint",
    "long": "int",
}

CS_PRIMITIVES = {
    "void", "int", "uint", "short", "ushort", "sbyte", "byte",
    "float", "double", "bool", "nuint", "ulong", "long", "IntPtr", "UIntPtr", "string"
}

COLLIDING_CORE_STUDIO_TYPES: set[str] = set()
FMOD_HANDLE_TYPES: set[str] = set()

TYPE_NAME_OVERRIDES = {
    "FMOD_3D_ATTRIBUTES": "Attributes3D",
}

CS_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
    "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
    "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
    "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
    "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
    "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
    "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
    "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
    "virtual", "void", "volatile", "while"
}

_KNOWN_SUBWORDS_RAW = [
    "0", "1", "2", "2d", "3", "3d", "4", "5", "6", "7", "8", "9", "aaudio", "absolute", "access", "accurate", "active", "add", "additive", "adpcm", "advanced", "affinity", "ahead", "aiff", "align", "alignment", "all", "alley", "alloc", "allocated", "allocation", "alloced", "allow", "already", "alsa", "ambient", "amp", "analyzing", "angle", "api", "arena", "array", "as", "asf", "asio", "async", "at", "at9", "attach", "attack", "attenuation", "attribs", "attributes", "audibility", "audible", "audio", "auditorium", "auth", "auto", "automatic", "aux", "axis", "back", "bad", "band", "bank", "bar", "bathroom", "beat", "becomes", "behavior", "biased", "bidi", "binary", "bit", "bits", "blackman", "blend", "block", "blocking", "bool", "boolean", "buffer", "buffered", "buffering", "buffers", "build", "bus", "by", "bypass", "bytes", "call", "callback", "callbacks", "camera", "cancel", "cant", "capacity", "capture", "card", "carpet", "carpetted", "cave", "cb", "ceiling", "cell", "center", "centroid", "ch0", "ch1", "ch2", "ch3", "ch4", "ch5", "ch6", "ch7", "ch8", "ch9", "change", "changed", "channel", "channels", "chk", "chorus", "city", "clean", "cleanup", "clip", "clock", "close", "closest", "code", "codec", "codecs", "command", "commands", "comment", "common", "complex", "compress", "compressed", "compression", "concert", "cone", "config", "connect", "connected", "connecting", "connection", "control", "controlled", "controller", "convolution", "cooldown", "copy", "core", "corridor", "could", "count", "cpu", "create", "created", "creator", "critical", "crossover", "cubic", "curr", "current", "cust", "custom", "cut", "data", "db", "debug", "decay", "decode", "decompress", "def", "default", "deferred", "delay", "delete", "density", "depth", "deregister", "desc", "description", "destroy", "destroyed", "detach", "detect", "device", "dft", "dialog", "diffusion", "direct", "direction", "disabled", "disconnect", "disconnected", "discrete", "disk", "display", "distance", "distortion", "distributed", "dls", "dma", "dolby", "done", "dont", "doppler", "double", "down", "driver", "drivers", "dry", "dsp", "duty", "dynamic", "dynamics", "early", "echo", "effects", "ejected", "elevation", "enable", "enabled", "encryption", "end", "entry", "eof", "eq", "error", "err", "errors", "event", "ex", "exclusive", "expand", "exponent", "expression", "extent", "external", "extra", "extreme", "face", "factor", "fade", "fader", "fadpcm", "fail", "failed", "fast", "feed", "feeder", "fft", "file", "filter", "final", "finite", "flac", "flags", "flange", "float", "flush", "fmod", "force", "forest", "format", "forward", "found", "foundation", "fraction", "frame", "free", "freq", "frequency", "from", "front", "fsb", "func", "function", "functions", "gain", "game", "generic", "geometry", "get", "global", "go", "goes", "granularity", "group", "grouping", "groups", "guid", "hall", "hallway", "hamming", "handed", "handle", "hangar", "hanning", "hardware", "harris", "has", "head", "header", "height", "hex", "high", "histogram", "hop", "hrtf", "http", "hwnd", "icecast", "id", "idle", "ids", "ignore", "imag", "immediate", "in", "inclusion", "inclusive", "index", "inf", "info", "init", "initial", "initialization", "initialize", "initialized", "input", "inputs", "instance", "int", "integer", "integrated", "internal", "interp", "invalid", "inverse", "ir", "is", "it", "key", "label", "labeled", "last", "late", "left", "len", "length", "lerp", "level", "levels", "lfe", "limiter", "line", "linear", "linked", "list", "listener", "listeners", "live", "living", "load", "loaded", "loading", "lock", "locked", "log", "long", "look", "loop", "lost", "lot", "loudness", "low", "lower", "lowest", "lrc", "makeup", "manager", "many", "mapping", "marker", "mask", "master", "matrix", "max", "media", "medium", "mem", "memory", "metadata", "meter", "metering", "method", "mid", "midi", "min", "minimum", "mismatch", "missing", "mix", "mixer", "mod", "mode", "momentary", "mono", "mountains", "move", "mpeg", "ms", "multi", "music", "mute", "name", "needs", "nested", "net", "network", "nnaudio", "no", "non", "none", "normal", "normalize", "normalized", "not", "notch", "nrt", "num", "number", "object", "objects", "occlusion", "of", "off", "ogg", "ohaudio", "ok", "oneshot", "only", "open", "operation", "opt", "opus", "or", "order", "orientation", "orig", "oscillator", "other", "out", "output", "outputs", "overall", "overlap", "override", "padded", "pan", "param", "parameter", "parameters", "params", "parent", "parking", "parse", "part", "parts", "pass", "path", "pattern", "pause", "paused", "pcm", "peak", "peaking", "percent", "percentile", "perform", "period", "persistent", "personal", "phase", "piecewise", "pipe", "pitch", "plain", "platform", "playback", "play", "played", "playing", "plug", "plugin", "plugins", "point", "points", "policy", "polygon", "polyphony", "pool", "port", "pos", "position", "post", "pre", "prefer", "preset", "priority", "pro", "process", "profile", "profiler", "programmer", "prop", "propagate", "properties", "property", "proxy", "ptr", "pulse", "quad", "quarry", "query", "queue", "ramp", "random", "range", "rate", "ratio", "raw", "read", "real", "realloc", "rear", "rears", "record", "recording", "rect", "ref", "reference", "register", "reinitialize", "relative", "release", "remove", "replay", "request", "resampler", "reserved", "reset", "resonance", "resource", "response", "restarted", "result", "resume", "retrieve", "retrieved", "return", "reverb", "right", "rms", "rolloff", "room", "rotation", "row", "s3m", "sample", "samples", "save", "scale", "schedule", "sdk", "search", "seed", "seek", "seeking", "send", "separation", "server", "set", "settings", "sewer", "sfx", "shape", "shelf", "shift", "short", "should", "shoutcast", "show", "side", "sided", "sidechain", "signature", "silence", "simple", "size", "skew", "skip", "sl", "slope", "snapshot", "socket", "software", "sound", "source", "space", "spatial", "speaker", "speakers", "spectral", "spectrum", "speed", "spline", "spread", "square", "squared", "stack", "stall", "standard", "start", "started", "starting", "starving", "state", "stats", "steal", "stereo", "stolen", "stone", "stop", "stopped", "stopping", "str", "stream", "streaming", "string", "studio", "subsound", "subsounds", "suggested", "sum", "surround", "suspend", "sustain", "sustaining", "sync", "synchronous", "sys", "system", "systems", "tag", "tags", "tail", "taper", "tapered", "target", "tell", "temp", "tempo", "term", "thread", "three", "threshold", "thru", "time", "timestamps", "to", "too", "tools", "top", "total", "trace", "track", "tracking", "transceiver", "transmit", "tremolo", "triangle", "true", "truncated", "tty", "type", "uid", "underrun", "underwater", "unencrypted", "ungroup", "unimplemented", "uninitialized", "unique", "unit", "unknown", "unload", "unloaded", "unloading", "unlock", "unregister", "unsafe", "unsupported", "up", "update", "updated", "upper", "url", "usage", "use", "user", "utf16", "utf16be", "utf8", "val", "valid", "value", "values", "vca", "vector", "vel", "velocity", "version", "vertex", "vertices", "very", "vibration", "virtual", "voice", "vol", "volume", "vorbis", "warning", "was", "wav", "wave", "webaudio", "weight", "weighting", "wet", "width", "window", "winsonic", "word", "worklet", "world", "would", "write", "writer", "x", "xm", "xma", "y", "z", "zoom", "busy", "compressor", "hf", "inside", "maximizer", "maximum", "outside", "ready", "through", "with",
    "include", "included", "including", "binaural", "ambisonic", "ambisonics", "timeline"
]
# Set for O(1) membership; sorted list for greedy longest-prefix matching
KNOWN_SUBWORDS = set(_KNOWN_SUBWORDS_RAW)
_SORTED_SUBWORDS = sorted(_KNOWN_SUBWORDS_RAW, key=len, reverse=True)

def split_camel(s: str) -> list[str]:
    """Split a camelCase or PascalCase identifier into words, preserving acronyms and digits."""
    s1 = re.sub(r'([a-z0-9])([A-Z])', r'\1_\2', s)
    s2 = re.sub(r'([A-Z]+)([A-Z][a-z])', r'\1_\2', s1)
    s3 = re.sub(r'([a-zA-Z])([0-9])', r'\1_\2', s2)
    s4 = re.sub(r'([0-9])([a-zA-Z])', r'\1_\2', s3)
    return [p for p in s4.split('_') if p]

def learn_subwords_from_classes(classes: dict[str, dict]) -> None:
    """Discover subwords automatically from C++ camelCase method names."""
    new_words = set()
    for cls in classes.values():
        for m in cls.get('methods', []):
            for w in split_camel(m.get('name', '')):
                low = w.lower()
                if len(low) > 1 and low not in KNOWN_SUBWORDS:
                    new_words.add(low)
    if new_words:
        global _SORTED_SUBWORDS
        KNOWN_SUBWORDS.update(new_words)
        _SORTED_SUBWORDS = sorted(KNOWN_SUBWORDS, key=len, reverse=True)
        split_into_known_parts.cache_clear()
        pascal_case.cache_clear()
        camel_case.cache_clear()


@functools.lru_cache(maxsize=None)
def split_into_known_parts(word: str) -> list[str]:
    """Split a single word into known subwords using memoized backtracking."""
    s = word.lower()
    if not s:
        return []
    memo: dict[str, list[str] | None] = {}
    
    def partition(text: str) -> list[str] | None:
        if not text:
            return []
        if text in memo:
            return memo[text]
        if text in KNOWN_SUBWORDS or (text.endswith('s') and text[:-1] in KNOWN_SUBWORDS):
            res = [text]
        else:
            res = next(([sub] + r for sub in _SORTED_SUBWORDS if text.startswith(sub) and (r := partition(text[len(sub):])) is not None), None)
        memo[text] = res
        return res

    return partition(s) or [s]

def get_parts(s: str) -> list[str]:
    """Split a snake_case string into parts using known subwords."""
    return [part for rp in s.split('_') if rp for part in split_into_known_parts(rp)]

def _capitalize_part(p: str) -> str:
    """Title-case a single word part, honouring the ACRONYMS table."""
    up = p.upper()
    return ACRONYMS[up] if up in ACRONYMS else p[0].upper() + p[1:].lower()

@functools.lru_cache(maxsize=None)
def pascal_case(s: str) -> str:
    """Convert a C identifier to PascalCase, strip FMOD prefixes, and handle leading digits."""
    for prefix in ("FMOD_STUDIO_", "FMOD_Studio_", "FMOD_", "fmod_"):
        if s.startswith(prefix):
            s = s[len(prefix):]
            break
    val = "".join(_capitalize_part(p) for p in get_parts(s) if p)
    return f"_{val}" if val and val[0].isdigit() else val

@functools.lru_cache(maxsize=None)
def camel_case(s: str) -> str:
    """Convert a C identifier to camelCase and handle leading digits."""
    parts = get_parts(s)
    if not parts:
        return ""
    val = parts[0].lower() + "".join(_capitalize_part(p) for p in parts[1:])
    return f"_{val}" if val and val[0].isdigit() else val

def get_type_name(name: str) -> str:
    """Retrieve C# override name or generate PascalCase name for a type."""
    return TYPE_NAME_OVERRIDES.get(name) or pascal_case(name)

def escape_keyword(name: str) -> str:
    """Prefix C# keywords with @."""
    return f"@{name}" if name in CS_KEYWORDS else name

def translate_param_name(name: str) -> str:
    """Convert parameter name to camelCase and escape C# keywords."""
    return escape_keyword(camel_case(name)) if name else name


def translate_type(c_type: str, callbacks: dict | None = None, is_studio: bool = False, type_map: dict | None = None) -> str:
    """Translate C/C++ types to their corresponding C# representation."""
    # Normalize C type name
    t = re.sub(r'\bconst\b', '', c_type).strip()
    t = re.sub(r'^(enum|struct)\s+', '', t).strip()
    t = re.sub(r'\s*\*\s*', '*', re.sub(r'\s+', ' ', t)).strip()

    # Peel trailing pointer stars
    stars = "*" * (len(t) - len(t.rstrip("*")))
    t = t.rstrip("*").strip()

    t_clean = t
    if "::" in t_clean:
        t_clean = t_clean.split("::")[-1]
    if t_clean in FMOD_HANDLE_TYPES and stars.endswith("*"):
        stars = stars[:-1]

    if callbacks and t in callbacks:
        if not stars:
            alias = get_type_name(t)
            if is_studio and alias in COLLIDING_CORE_STUDIO_TYPES and t.startswith("FMOD_") and not t.startswith("FMOD_STUDIO_"):
                return f"Core{alias}"
            return alias
        cb = callbacks[t]
        param_types = [translate_type(p['type'], callbacks, is_studio=is_studio, type_map=type_map) for p in cb['params']]
        ret = translate_type(cb['return_type'], callbacks, is_studio=is_studio, type_map=type_map)
        return f"delegate* unmanaged[Cdecl]<{', '.join(param_types + [ret])}>{stars}"

    active_type_map = type_map if type_map is not None else TYPE_MAP
    base = active_type_map.get(t) or TYPE_NAME_OVERRIDES.get(t) or pascal_case(t)
    if is_studio and base in COLLIDING_CORE_STUDIO_TYPES and t.startswith("FMOD_") and not t.startswith("FMOD_STUDIO_"):
        base = "Fmod." + base
    return base + stars

def translate_type_cpp(cpp_type: str, callbacks: dict | None = None, is_studio: bool = False, type_map: dict | None = None) -> str:
    """Translate C++ namespace-qualified types to their corresponding C# representation."""
    t = re.sub(r'\b(const|struct|enum|class)\b', '', cpp_type).strip()
    is_core = t.startswith("FMOD::") and not t.startswith("FMOD::Studio::")
    t = t.removeprefix("FMOD::Studio::").removeprefix("FMOD::")
    res = translate_type(t, callbacks, is_studio=is_studio, type_map=type_map)
    if is_core and is_studio and not res.startswith("Fmod.") and res.replace("*", "").strip() in COLLIDING_CORE_STUDIO_TYPES:
        res = "Fmod." + res
    return res

def qualify_type_for_alias(cs_type: str, is_studio: bool, studio_cs_names: set[str]) -> str:
    """Qualify FMOD types with Fmod. or Fmod.Studio. for file-scoped using aliases."""
    stars = '*' * (len(cs_type) - len(cs_type.rstrip('*')))
    base = cs_type.rstrip('*').strip()
    if base in CS_PRIMITIVES or base.startswith('Fmod.') or base.startswith('System.'):
        return cs_type
    if is_studio and base in studio_cs_names:
        return f"Fmod.Studio.{base}{stars}"
    return f"Fmod.{base}{stars}"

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
    if cb_name in current_visited or cb_name not in callbacks:
        return "void*"
    next_visited = current_visited | {cb_name}
    cb = callbacks[cb_name]

    def _conv(raw_type: str) -> str:
        t_norm = re.sub(r'\b(const|struct|enum|class)\b', '', raw_type).strip()
        stars = '*' * (len(t_norm) - len(t_norm.rstrip('*')))
        t = t_norm.rstrip('*').strip()
        if t in callbacks:
            return f"{expand_callback_to_fnptr(t, callbacks, is_studio, studio_cs_names, type_map, next_visited)}{stars}"
        cs = translate_type(raw_type, callbacks=None, is_studio=is_studio, type_map=type_map)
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
    alias = alias_override or get_type_name(cb_name)
    fnptr = expand_callback_to_fnptr(cb_name, effective_callbacks, is_studio, studio_cs_names, type_map)
    return f"using unsafe {alias} = {fnptr};"

def get_common_prefix(names: list[str]) -> str:
    """Find common prefix among multiple string identifiers, ending at an underscore."""
    if not names:
        return ""
    shortest = min(names, key=len)
    for i, char in enumerate(shortest):
        if any(other[i] != char for other in names):
            prefix = shortest[:i]
            break
    else:
        prefix = shortest
    idx = prefix.rfind('_')
    return prefix[:idx + 1] if idx != -1 else prefix

def translate_enum_member(member_name: str, prefix: str) -> str:
    """Translate an enum member name by stripping the common prefix and converting to PascalCase."""
    name = member_name[len(prefix):] if prefix and member_name.startswith(prefix) else member_name
    return pascal_case(name)

def clean_header_comment(comment_text: str | None) -> str | None:
    if not comment_text:
        return None
    lines = []
    for line in comment_text.splitlines():
        line = line.strip()
        line = line.removeprefix("/*").removesuffix("*/").strip()
        line = line.removeprefix("//").strip()
        if line.startswith("*"):
            if re.match(r'^\*+$', line):
                continue
            line = line[1:].strip()
        if line and not re.match(r'^[=\*\-#\s\+]+$', line):
            lines.append(line)
    return "\n".join(lines) if lines else None

def format_comment_as_regular(comment_text: str | None, indent_str: str = "    ") -> list[str]:
    cleaned = clean_header_comment(comment_text)
    if not cleaned:
        return []
    return ["", *[f"{indent_str}// {line}" for line in cleaned.split('\n')], ""]

def parse_error_strings(errors_header_path: str) -> dict[str, str]:
    path = Path(errors_header_path)
    if not path.exists():
        return {}
    content = path.read_text(encoding='utf-8', errors='ignore')
    return {m.group(1): m.group(2)
            for m in re.finditer(r'case\s+(FMOD_ERR_\w+|FMOD_OK):\s*return\s*"(.*?)";', content)}

def generate_cpp_method(class_name: str, method: dict, parsed_data: dict, is_studio: bool, effective_callbacks: dict | None = None, type_map: dict | None = None) -> list[str] | None:
    """Generate C# wrapper methods for FMOD C++ objects that redirect calls to flat P/Invokes."""
    if class_name == "ChannelControl" and method['is_static']:
        return None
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
    if not flat_func:
        return None
        
    params_decl = []
    call_args = []
    pre_call_lines = []
    post_call_lines = []
    callbacks = effective_callbacks if effective_callbacks is not None else parsed_data.get('callbacks', {})
    
    if not method['is_static']:
        call_args.append("this")
        
    flat_params = flat_func.get('params', [])
    if len(method['params']) + (0 if method['is_static'] else 1) != len(flat_params):
        return None

    for idx, p in enumerate(method['params']):
        p_name = translate_param_name(p['name'])
        p_type = p['type']
        cs_type = translate_type_cpp(p_type, callbacks, is_studio=is_studio, type_map=type_map)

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
    ret_type = translate_type_cpp(method['return_type'], callbacks, is_studio=is_studio, type_map=type_map)
    
    lines = []
    if method['comment'] and (cleaned := clean_header_comment(method['comment'])):
        lines += ["", *[f"        // {cl}" for cl in cleaned.split('\n')], ""]
            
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

# ---------------------------------------------------------------------------
# Shared helpers used by generate_bindings
# ---------------------------------------------------------------------------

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
            if depth == 0:
                return False
    return depth == 1

def safe_eval_expr(expr_str: str, defines: dict[str, str], visited: set[str] | None = None) -> int | None:
    current_visited = set(visited) if visited is not None else set()
    s = expr_str.strip()
    while _is_enclosed_in_parens(s):
        s = s[1:-1].strip()

    # Strip C casts: (int), (unsigned int), (FMOD_...)
    s = re.sub(
        r'\(\s*(?:unsigned\s+int|unsigned\s+short|unsigned\s+long\s+long|unsigned\s+long|long\s+long|long|int|FMOD_\w+)\s*\)(?=\s*\S)',
        '', s
    )
    # Strip integer suffixes (ULL, LL, UL, U, L)
    s = re.sub(r'\b(0x[0-9a-fA-F]+|\d+)[uUlL]+\b', r'\1', s)
    
    try:
        return int(s, 0)
    except ValueError:
        pass

    def _sub_define(m: re.Match) -> str:
        k = m.group(0)
        if k in defines and k not in current_visited:
            sub_val = safe_eval_expr(defines[k], defines, current_visited | {k})
            if sub_val is not None:
                return str(sub_val)
        return k

    s_sub = re.sub(r'\b[A-Za-z_][A-Za-z0-9_]*\b', _sub_define, s)
    
    try:
        tree = ast.parse(s_sub, mode='eval')
        def _eval_node(node):
            if isinstance(node, ast.Expression):
                return _eval_node(node.body)
            elif isinstance(node, ast.Constant) and isinstance(node.value, int):
                return node.value
            elif isinstance(node, ast.UnaryOp):
                operand = _eval_node(node.operand)
                if isinstance(node.op, ast.UAdd): return +operand
                if isinstance(node.op, ast.USub): return -operand
                if isinstance(node.op, ast.Invert): return ~operand
            elif isinstance(node, ast.BinOp):
                left = _eval_node(node.left)
                right = _eval_node(node.right)
                if isinstance(node.op, ast.Add): return left + right
                if isinstance(node.op, ast.Sub): return left - right
                if isinstance(node.op, ast.Mult): return left * right
                if isinstance(node.op, ast.FloorDiv): return left // right
                if isinstance(node.op, ast.LShift): return left << right
                if isinstance(node.op, ast.RShift): return left >> right
                if isinstance(node.op, ast.BitOr): return left | right
                if isinstance(node.op, ast.BitAnd): return left & right
                if isinstance(node.op, ast.BitXor): return left ^ right
            raise ValueError(f"Unsupported AST node: {type(node)}")
        return _eval_node(tree)
    except Exception:
        return None

def resolve_constant(val_str: str, defines: dict[str, str], visited: set[str] | None = None) -> int:
    """Resolve a C constant string (possibly a named define) to an integer."""
    res = safe_eval_expr(val_str, defines, visited)
    return res if res is not None else 1

def clean_define_value(
    raw_val: str,
    parsed_data: dict,
    c_prefix: str,
    matching_define_names: set[str],
    enum_member_map: dict[str, str] | None = None
) -> str:
    """Strip C casts and replace known define names with their C# equivalents."""
    val = raw_val.strip()
    while _is_enclosed_in_parens(val):
        val = val[1:-1].strip()
    val = re.sub(
        r'\(\s*(?:unsigned\s+int|unsigned\s+short|unsigned\s+long\s+long|unsigned\s+long|long\s+long|long|int|FMOD_\w+)\s*\)(?=\s*\S)',
        '', val
    )
    val = re.sub(r'\b(0x[0-9a-fA-F]+|\d+)(?:ULL|LLU|UL|LU|LL|U|L)\b', r'\1', val, flags=re.IGNORECASE).strip()
    while _is_enclosed_in_parens(val):
        val = val[1:-1].strip()

    defines = parsed_data.get('defines', {})
    def _replace_ident(match: re.Match) -> str:
        k = match.group(0)
        if k in matching_define_names:
            return translate_enum_member(k, c_prefix)
        if enum_member_map and k in enum_member_map:
            return enum_member_map[k]
        if k in defines:
            return pascal_case(k)
        return k

    return re.sub(r'\b[A-Za-z_][A-Za-z0-9_]*\b', _replace_ident, val)

def generate_bindings(
    parsed_data: dict,
    is_studio: bool,
    error_strings: dict[str, str] | None = None,
    extra_callbacks: dict[str, dict] | None = None,
    type_map: dict | None = None
) -> str:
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
        if tuint not in enums_to_generate:
            continue
        cs_enum_name = get_type_name(tuint)
        mdefines = get_matching_defines(tuint, parsed_data)
        c_pfx = get_common_prefix([md[0] for md in mdefines])
        for dname, _ in mdefines:
            enum_member_map[dname] = f"{cs_enum_name}.{translate_enum_member(dname, c_pfx)}"

    typedef_types = parsed_data['typedef_uint_types']
    for tuint in parsed_data.get('typedef_uints', []):
        if tuint not in enums_to_generate:
            raw_type = typedef_types.get(tuint, "uint")
            active_type_map[tuint] = translate_type(raw_type, effective_callbacks, is_studio=is_studio, type_map=active_type_map)

    for alias, csharp_type in parsed_data.get('typedef_aliases', {}).items():
        if alias not in enums_to_generate:
            cleaned_target = csharp_type.strip()
            for kw in ("enum ", "struct "):
                if cleaned_target.startswith(kw):
                    cleaned_target = cleaned_target[len(kw):].strip()
            if cleaned_target != alias:
                active_type_map[alias] = translate_type(cleaned_target, effective_callbacks, is_studio=is_studio, type_map=active_type_map)

    body_lines = []
    
    used_defines = set()
    dname_types = {}
    
    for tuint in parsed_data['typedef_uints']:
        if tuint not in enums_to_generate:
            continue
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
                clean_val = clean_define_value(dval, parsed_data, "", set(), enum_member_map=enum_member_map)
                is_array = False
                elem_type = "float"
                if clean_val.startswith("{") and clean_val.endswith("}"):
                    is_array = True
                    items = [i.strip() for i in clean_val[1:-1].strip().split(',')]
                    inner = ", ".join(
                        (i + "f" if "." in i and not i.endswith(("f", "F")) else i) for i in items
                    )
                
                comment_lines = format_comment_as_regular(decl.get('comment'), "    ")
                if comment_lines:
                    body_lines.extend(comment_lines)

                if is_array:
                    body_lines.append(f"    public static readonly {elem_type}[] {cs_dname} = [ {inner} ];")
                else:
                    const_type = "int"
                    if '"' in clean_val:
                        const_type = "string"
                    elif "0x" in clean_val.lower():
                        hex_tokens = re.findall(r'0x([0-9a-fA-F]+)', clean_val)
                        if any(len(h.lstrip("0") or "0") > 8 for h in hex_tokens):
                            const_type = "ulong"
                            clean_val = re.sub(
                                r'\b(0x[0-9a-fA-F]+)(?![uUlL])\b',
                                lambda m: m.group(1) + 'UL' if len(m.group(1)[2:].lstrip('0') or '0') > 8 else m.group(1),
                                clean_val
                            )
                        else:
                            const_type = "uint"
                    elif "f" in clean_val.lower() and "." in clean_val:
                        const_type = "float"
                    else:
                        for known_name in sorted(dname_types.keys(), key=len, reverse=True):
                            if re.search(r'\b' + re.escape(known_name) + r'\b', clean_val):
                                const_type = dname_types[known_name]
                                break
                    dname_types[cs_dname] = const_type
                    if const_type == "float" and not clean_val.endswith("f") and not clean_val.endswith("F") and "." in clean_val:
                        clean_val += "f"
                    elif clean_val.startswith("~"):
                        if const_type == "uint":
                            clean_val = f"unchecked((uint)({clean_val}))"
                        elif const_type == "ulong":
                            clean_val = f"unchecked((ulong)({clean_val}))"
                    body_lines.append(f"    public const {const_type} {cs_dname} = {clean_val};")

            case 'handle':
                handle = decl['name']
                if handle in parsed_data['structs']:
                    continue
                cs_handle_name = get_type_name(handle)
                body_lines.extend(format_comment_as_regular(decl.get('comment'), "    "))

                body_lines += [
                    f"    public readonly unsafe partial struct {cs_handle_name} : IEquatable<{cs_handle_name}>",
                    "    {",
                    "        public readonly void* Handle;",
                    f"        public {cs_handle_name}(void* handle) => Handle = handle;",
                    f"        public bool Equals({cs_handle_name} other) => Handle == other.Handle;",
                    f"        public override bool Equals(object? obj) => obj is {cs_handle_name} other && Equals(other);",
                    "        public override int GetHashCode() => ((IntPtr)Handle).GetHashCode();",
                    f"        public static bool operator ==({cs_handle_name} left, {cs_handle_name} right) => left.Handle == right.Handle;",
                    f"        public static bool operator !=({cs_handle_name} left, {cs_handle_name} right) => left.Handle != right.Handle;"
                ]
                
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
                    if is_204_or_newer:
                        body_lines += [
                            "",
                            "        // Backward compatibility with FMOD < 2.04",
                            "        public Result SetChannelFormat(ChannelMask channelMask, int numChannels, SpeakerMode sourceSpeakerMode) {",
                            "            return SetInputChannelFormat(numChannels, sourceSpeakerMode);",
                            "        }",
                            "",
                            "        public Result GetChannelFormat(ChannelMask *channelMask, int *numChannels, SpeakerMode *sourceSpeakerMode) {",
                            "            if (channelMask != null) *channelMask = ChannelMask.Stereo;",
                            "            return GetInputChannelFormat(numChannels, sourceSpeakerMode);",
                            "        }",
                            "",
                            "        public Result GetOutputChannelFormat(ChannelMask inMask, int inChannels, SpeakerMode inSpeakerMode,",
                            "                                             ChannelMask *outMask, int *outChannels, SpeakerMode *outSpeakerMode) {",
                            "            if (outMask != null) *outMask = ChannelMask.Stereo;",
                            "            return GetOutputChannelFormat(inChannels, inSpeakerMode, outChannels, outSpeakerMode);",
                            "        }",
                            "",
                            "        public Result GetInfo(sbyte *name, uint *version, int *channels, int *configWidth, int *configHeight) {",
                            "            if (configWidth != null) *configWidth = 0;",
                            "            if (configHeight != null) *configHeight = 0;",
                            "            DspMode mode;",
                            "            return GetInfo(name, version, channels, &mode);",
                            "        }",
                            "",
                            "        public Result ShowConfigDialog(void *hwnd, bool show) {",
                            "            return Result.ErrUnsupported;",
                            "        }",
                        ]
                    else:
                        body_lines += [
                            "",
                            "        // Forward compatibility with FMOD >= 2.04",
                            "        public Result SetInputChannelFormat(int inChannels, SpeakerMode inMode) {",
                            "            return SetChannelFormat(ChannelMask.Stereo, inChannels, inMode);",
                            "        }",
                            "",
                            "        public Result GetInputChannelFormat(int *inChannels, SpeakerMode *inMode) {",
                            "            ChannelMask mask;",
                            "            return GetChannelFormat(&mask, inChannels, inMode);",
                            "        }",
                            "",
                            "        public Result GetOutputChannelFormat(int inChannels, SpeakerMode inMode, int *outChannels, SpeakerMode *outMode) {",
                            "            ChannelMask outMask;",
                            "            return GetOutputChannelFormat(ChannelMask.Stereo, inChannels, inMode, &outMask, outChannels, outMode);",
                            "        }",
                        ]

                if cs_handle_name == "EventDescription":
                    func_get_min_max = parsed_data.get('functions_by_name', {}).get('fmod_studio_eventdescription_getminmaxdistance')
                    if func_get_min_max and len(func_get_min_max.get('params', [])) <= 3:
                        body_lines += [
                            "",
                            "        // Forward compatibility with FMOD >= 2.04",
                            "        public Result GetMinMaxDistance(float *min, float *max, bool includeOverrides) {",
                            "            return GetMinMaxDistance(min, max);",
                            "        }",
                        ]

                if cs_handle_name == "ChannelControl":
                    body_lines += [
                        "",
                        "        public static implicit operator ChannelControl(Channel channel) => new ChannelControl(channel.Handle);",
                        "        public static implicit operator ChannelControl(ChannelGroup group) => new ChannelControl(group.Handle);",
                        "        public static implicit operator Channel(ChannelControl control) => new Channel(control.Handle);",
                        "        public static implicit operator ChannelGroup(ChannelControl control) => new ChannelGroup(control.Handle);"
                    ]
                    
                body_lines += ["    }", ""]

            case 'enum':
                enum_name, fields = decl['data']
                cs_enum_name = get_type_name(enum_name)
                body_lines.extend(format_comment_as_regular(decl.get('comment'), "    "))

                f_names = [f[0] for f in fields]
                prefix = get_common_prefix(f_names)
                body_lines.append(f"    public enum {cs_enum_name} : int")
                body_lines.append("    {")
                for fname, fval in fields:
                    cs_fname = translate_enum_member(fname, prefix)

                    suffix = f" = {fval}," if fval is not None else ","
                    body_lines += [f"        {cs_fname}{suffix}", ""]
                body_lines += ["    }", ""]

            case 'typedef_uint':
                tuint = decl['name']
                if tuint not in enums_to_generate:
                    continue
                cs_enum_name = get_type_name(tuint)
                matching_defines = get_matching_defines(tuint, parsed_data)
                if matching_defines:
                    body_lines.extend(format_comment_as_regular(decl.get('comment'), "    "))

                    raw_type = decl['data'][1]
                    underlying_csharp = translate_type(raw_type, effective_callbacks, is_studio=is_studio, type_map=active_type_map)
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
                        cs_dname = translate_enum_member(dname, c_prefix)
                        clean_val = clean_define_value(dval, parsed_data, c_prefix, md_name_set, enum_member_map=enum_member_map)
                        if underlying_csharp in ("uint", "ulong", "ushort", "byte"):
                            if clean_val.startswith("~") or clean_val.startswith("-"):
                                clean_val = f"unchecked(({underlying_csharp})({clean_val}))"
                        def_comment = parsed_data['define_comments'].get(dname)
                        if def_comment:
                            cleaned = clean_header_comment(def_comment)
                            field_doc = ("\n".join(f"        // {line.strip()}" for line in cleaned.split('\n')) + "\n") if cleaned else ""
                            if field_doc:
                                body_lines.append(field_doc.rstrip())
                        body_lines += [f"        {cs_dname} = {clean_val},", ""]
                    body_lines += ["    }", ""]

            case 'struct':
                struct_name, fields = decl['data']
                cs_struct_name = get_type_name(struct_name)
                body_lines.extend(format_comment_as_regular(decl.get('comment'), "    "))

                def emit_field(fld: dict, indent: str) -> list[str]:
                    f_type = translate_type(fld['type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                    f_name = pascal_case(fld['name'])
                    if arr := fld.get('array_size'):
                        size = resolve_constant(arr, parsed_data['defines'])
                        if f_type in ("byte", "sbyte", "char", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "bool"):
                            return [f"{indent}public fixed {f_type} {f_name}[{size}];"]
                        return [f"{indent}// Array of {size} elements"] + [
                            f"{indent}public {f_type} {f_name}_{idx};" for idx in range(size)
                        ]
                    return [f"{indent}public {f_type} {f_name};"]

                def emit_union(fld: dict, parent_name: str, indent: str) -> list[str]:
                    raw_name = fld.get('name')
                    u_suffix = pascal_case(raw_name) if raw_name and raw_name != "union_value" else "Union"
                    u_type_name = f"{parent_name}{u_suffix}"
                    lines = [
                        f"{indent}[StructLayout(LayoutKind.Explicit)]",
                        f"{indent}public struct {u_type_name}",
                        f"{indent}{{"
                    ]
                    for uf in fld.get('fields', []):
                        uf_type = translate_type(uf['type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                        uf_name = pascal_case(uf['name'])
                        lines += [
                            f"{indent}    [FieldOffset(0)]",
                            f"{indent}    public {uf_type} {uf_name};"
                        ]
                    lines += [
                        f"{indent}}}",
                        "",
                        f"{indent}public {u_type_name} {u_suffix};"
                    ]
                    return lines

                body_lines += [
                    "    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]",
                    f"    public unsafe partial struct {cs_struct_name}",
                    "    {"
                ]
                for i, f in enumerate(fields):
                    if f['kind'] == 'union':
                        body_lines.extend(emit_union(f, cs_struct_name, "        "))
                    elif f['kind'] == 'struct':
                        nested_struct_name = f"{cs_struct_name}{pascal_case(f['name'])}"
                        body_lines += [
                            "        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]",
                            f"        public struct {nested_struct_name}",
                            "        {"
                        ]
                        for nf in f['fields']:
                            if nf.get('kind') == 'union':
                                body_lines.extend(emit_union(nf, nested_struct_name, "            "))
                            else:
                                body_lines.extend(emit_field(nf, "            "))
                        body_lines += [
                            "        }",
                            "",
                            f"        public {nested_struct_name} {pascal_case(f['name'])};"
                        ]
                    else:
                        body_lines.extend(emit_field(f, "        "))
                    if i < len(fields) - 1:
                        body_lines.append("")
                body_lines += ["    }", ""]

            case 'function':
                func = decl['data']
                c_name = func['name']
                csharp_func_name = pascal_case(c_name)
                ret_type = translate_type(func['return_type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                params_list = []
                for p in func['params']:
                    p_name = translate_param_name(p['name'])
                    if p['type'].strip() == "bool":
                        params_list.append(f"[MarshalAs(UnmanagedType.I1)] bool {p_name}")
                    else:
                        p_type_cs = translate_type(p['type'], effective_callbacks, is_studio=is_studio, type_map=active_type_map)
                        params_list.append(f"{p_type_cs} {p_name}")
                params_str = ", ".join(params_list)
                entry_point = get_entry_point(c_name, is_studio)
                
                comment_lines = format_comment_as_regular(decl.get('comment'), "    ")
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
        body_lines += [
            "    /// <summary>",
            "    ///     Helper method to return the English explanation of FMOD error codes.",
            "    /// </summary>",
            "    public static string ErrorString(Result errcode)",
            "    {",
            "        return errcode switch",
            "        {",
            *[f'            Result.{translate_enum_member(code, "FMOD_")} => "{text}",' for code, text in error_strings.items()],
            '            _ => $"Unknown error ({errcode})"',
            "        };",
            "    }",
            ""
        ]

    # Flatten multi-line strings and collapse consecutive blank lines
    cleaned_body = []
    for line in (sub for raw in body_lines for sub in raw.split('\n')):
        if line == "" and cleaned_body and cleaned_body[-1] == "":
            continue
        cleaned_body.append(line)

    alias_lines = []
    if is_studio:
        studio_type_names = set(parsed_data.get('handles', [])) | set(parsed_data.get('enums', {}).keys()) | set(parsed_data.get('structs', {}).keys()) | enums_to_generate
        studio_cs_names = {get_type_name(t) for t in studio_type_names}
        used_cb_names = set(parsed_data.get('callbacks', {}).keys())

        def _check_cb_type(raw_type: str):
            clean_type = re.sub(r'\b(const|struct|enum|class)\b', '', raw_type)
            clean_type = re.sub(r'[* ]', '', clean_type)
            if clean_type in effective_callbacks:
                used_cb_names.add(clean_type)

        def _scan_field_callbacks(field_list):
            for f in field_list:
                if f.get('kind') in ('union', 'struct'):
                    _scan_field_callbacks(f.get('fields', []))
                else:
                    _check_cb_type(f.get('type', ''))

        for s_data in parsed_data.get('structs', {}).values():
            _scan_field_callbacks(s_data)
        for f_data in parsed_data.get('functions', []):
            for p in f_data.get('params', []):
                _check_cb_type(p.get('type', ''))
        for cls_data in parsed_data.get('classes', {}).values():
            for m in cls_data.get('methods', []):
                for p in m.get('params', []):
                    _check_cb_type(p.get('type', ''))

        added = True
        while added:
            added = False
            for cb_name in list(used_cb_names):
                cb_def = effective_callbacks.get(cb_name)
                if cb_def:
                    for p in cb_def.get('params', []):
                        clean_type = re.sub(r'\b(const|struct|enum|class)\b', '', p.get('type', ''))
                        clean_type = re.sub(r'[* ]', '', clean_type)
                        if clean_type in effective_callbacks and clean_type not in used_cb_names:
                            used_cb_names.add(clean_type)
                            added = True
                    ret_clean = re.sub(r'\b(const|struct|enum|class)\b', '', cb_def.get('return_type', ''))
                    ret_clean = re.sub(r'[* ]', '', ret_clean)
                    if ret_clean in effective_callbacks and ret_clean not in used_cb_names:
                        used_cb_names.add(ret_clean)
                        added = True

        emitted_aliases = set()
        for cb_name in sorted(used_cb_names):
            if cb_name in effective_callbacks:
                alias = get_type_name(cb_name)
                if alias in COLLIDING_CORE_STUDIO_TYPES and cb_name.startswith("FMOD_") and not cb_name.startswith("FMOD_STUDIO_"):
                    alias = f"Core{alias}"
                if alias in emitted_aliases:
                    continue
                emitted_aliases.add(alias)
                alias_lines.append(format_callback_alias(
                    cb_name, effective_callbacks[cb_name], effective_callbacks,
                    is_studio=True, studio_cs_names=studio_cs_names, type_map=active_type_map,
                    alias_override=alias
                ))
    else:
        emitted_aliases = set()
        for cb_name, cb in parsed_data.get('callbacks', {}).items():
            alias = get_type_name(cb_name)
            if alias in emitted_aliases:
                continue
            emitted_aliases.add(alias)
            alias_lines.append(format_callback_alias(
                cb_name, cb, effective_callbacks,
                is_studio=False, studio_cs_names=set(), type_map=active_type_map,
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

    if is_studio:
        body = [
            "public static unsafe partial class Fmod",
            "{",
            "    public static unsafe partial class Studio",
            "    {",
            "#if GODOT_IOS || IOS",
            '        public const string DllName = "__Internal";',
            "#else",
            '        public const string DllName = "fmodstudio";',
            "#endif",
            "",
            *("    " + line if line else "" for line in cleaned_body),
            "    }",
            "}",
        ]
    else:
        body = [
            "public static unsafe partial class Fmod",
            "{",
            "#if GODOT_IOS || IOS",
            '    public const string DllName = "__Internal";',
            "#else",
            '    public const string DllName = "fmod";',
            "#endif",
            "",
            *cleaned_body,
            "}",
        ]

    return "\n".join(header + body)

def get_entry_point(c_name: str, is_studio: bool) -> str:
    if not is_studio and c_name.startswith("FMOD_"):
        return "FMOD5_" + c_name[5:]
    return c_name

def _create_clang_index() -> clang.cindex.Index:
    """Ensure libclang shared library is located and loaded across Windows, macOS, and Linux."""
    if clang.cindex.Config.loaded:
        return clang.cindex.Index.create()
    try:
        return clang.cindex.Index.create()
    except clang.cindex.LibclangError:
        pass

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
        except Exception:
            continue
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
        if not filepath:
            return False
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
        if _is_function_like_macro(node):
            return None
        tokens = list(node.get_tokens())
        if len(tokens) > 1:
            return " ".join(t.spelling for t in tokens[1:])
        return ""

    def parse_struct_fields(self, node: clang.cindex.Cursor) -> list[dict]:
        fields = []
        children = list(node.get_children())
        seen_compound_decls = set()
        i = 0
        while i < len(children):
            child = children[i]
            if child.kind in (clang.cindex.CursorKind.UNION_DECL, clang.cindex.CursorKind.STRUCT_DECL):
                seen_compound_decls.add(child.canonical)
                compound_fields = self.parse_struct_fields(child)
                name = child.spelling
                has_field_decl = False
                if i + 1 < len(children):
                    nxt = children[i + 1]
                    if nxt.kind == clang.cindex.CursorKind.FIELD_DECL and (
                        nxt.type.get_declaration() == child
                        or nxt.type.get_canonical().get_declaration() == child.canonical
                        or nxt.type.get_canonical().get_declaration() == child
                    ):
                        name = nxt.spelling
                        seen_compound_decls.add(nxt.type.get_canonical().get_declaration().canonical)
                        has_field_decl = True
                        i += 1
                if child.kind == clang.cindex.CursorKind.UNION_DECL:
                    if child.is_anonymous() or not name:
                        name = "union_value"
                    fields.append({
                        'kind': 'union',
                        'name': name,
                        'fields': compound_fields
                    })
                elif has_field_decl:
                    fields.append({
                        'kind': 'struct',
                        'name': name,
                        'fields': compound_fields
                    })
                elif child.is_anonymous() or not name:
                    fields.extend(compound_fields)
            elif child.kind == clang.cindex.CursorKind.FIELD_DECL:
                type_spelling = child.type.spelling
                type_decl = child.type.get_canonical().get_declaration()
                if type_decl and type_decl.canonical in seen_compound_decls:
                    i += 1
                    continue
                if child.is_anonymous() or (type_decl and type_decl.is_anonymous()) or "anonymous" in type_spelling or "unnamed" in type_spelling:
                    if type_decl and type_decl.kind == clang.cindex.CursorKind.STRUCT_DECL:
                        seen_compound_decls.add(type_decl.canonical)
                        struct_fields = self.parse_struct_fields(type_decl)
                        fields.extend(struct_fields)
                        i += 1
                        continue
                    elif type_decl and type_decl.kind == clang.cindex.CursorKind.UNION_DECL:
                        seen_compound_decls.add(type_decl.canonical)
                        union_fields = self.parse_struct_fields(type_decl)
                        name = child.spelling if child.spelling and not child.is_anonymous() else "union_value"
                        fields.append({
                            'kind': 'union',
                            'name': name,
                            'fields': union_fields
                        })
                        i += 1
                        continue
                    i += 1
                    continue
                array_size = None
                if child.type.kind == clang.cindex.TypeKind.CONSTANTARRAY:
                    total_count = 1
                    elem_type = child.type
                    while elem_type.kind == clang.cindex.TypeKind.CONSTANTARRAY:
                        total_count *= elem_type.element_count
                        elem_type = elem_type.get_array_element_type()
                    array_size = str(total_count)
                    type_spelling = elem_type.spelling
                
                fields.append({
                    'kind': 'field',
                    'name': child.spelling,
                    'type': type_spelling,
                    'array_size': array_size
                })
            i += 1
        return fields

    def extract_data(self, tu: clang.cindex.TranslationUnit, target_dir: Path) -> dict:
        data = {
            'handles': [],
            'typedef_uints': [],
            'defines': {},
            'enums': {},
            'structs': {},
            'callbacks': {},
            'functions': [],
            'classes': {},
            'typedef_aliases': {},
            'declarations': []
        }

        seen_decls = set()
        ast_entries: list[tuple[clang.cindex.CursorKind, str, str, int, clang.cindex.Cursor]] = []
        CONTAINERS = {
            clang.cindex.CursorKind.TRANSLATION_UNIT,
            clang.cindex.CursorKind.NAMESPACE,
            clang.cindex.CursorKind.LINKAGE_SPEC,
            clang.cindex.CursorKind.UNEXPOSED_DECL
        }

        def visit(node: clang.cindex.Cursor) -> None:
            filepath = node.location.file.name if node.location.file else None
            is_target = filepath and self.is_file_in_dir(filepath, target_dir)

            kind = node.kind
            name = node.spelling
            decl_key = (kind, name)

            if not is_target and kind not in CONTAINERS:
                return

            if is_target and node.location.line and kind not in CONTAINERS:
                ast_entries.append((kind, name, filepath, node.location.line, node))

            if is_target:
                match kind:
                    case clang.cindex.CursorKind.MACRO_DEFINITION:
                        if (name.startswith("FMOD_") or name.startswith("FMOD_STUDIO_")) and \
                           not name.endswith("_H") and name not in ("F_API", "F_CALL", "F_EXPORT"):
                            val = self.get_macro_value(node)
                            if val and decl_key not in seen_decls:
                                seen_decls.add(decl_key)
                                data['defines'][name] = val
                                data['declarations'].append({
                                    'kind': 'define',
                                    'name': name,
                                    'data': (name, val),
                                    'comment': node.raw_comment
                                })

                    case clang.cindex.CursorKind.ENUM_DECL:
                        if name and decl_key not in seen_decls:
                            seen_decls.add(decl_key)
                            fields = [
                                (child.spelling, str(child.enum_value))
                                for child in node.get_children()
                                if child.kind == clang.cindex.CursorKind.ENUM_CONSTANT_DECL
                            ]
                            data['enums'][name] = fields
                            data['declarations'].append({
                                'kind': 'enum',
                                'name': name,
                                'data': (name, fields),
                                'comment': node.raw_comment
                            })

                    case clang.cindex.CursorKind.STRUCT_DECL:
                        has_fields = any(c.kind == clang.cindex.CursorKind.FIELD_DECL for c in node.get_children())
                        if name and has_fields and decl_key not in seen_decls:
                            seen_decls.add(decl_key)
                            fields = self.parse_struct_fields(node)
                            data['structs'][name] = fields
                            data['declarations'].append({
                                'kind': 'struct',
                                'name': name,
                                'data': (name, fields),
                                'comment': node.raw_comment
                            })

                    case clang.cindex.CursorKind.TYPEDEF_DECL:
                        underlying = node.underlying_typedef_type
                        canonical = underlying.get_canonical()
                        
                        if canonical.kind == clang.cindex.TypeKind.POINTER and canonical.get_pointee().kind == clang.cindex.TypeKind.FUNCTIONPROTO:
                            if name and decl_key not in seen_decls:
                                seen_decls.add(decl_key)
                                pointee = canonical.get_pointee()
                                params = [
                                    {'name': c.spelling, 'type': c.type.spelling}
                                    for c in node.get_children()
                                    if c.kind == clang.cindex.CursorKind.PARM_DECL
                                ] or [
                                    {'name': f"param{i}", 'type': t.spelling}
                                    for i, t in enumerate(pointee.argument_types())
                                ]
                                
                                data['callbacks'][name] = {
                                    'name': name,
                                    'return_type': pointee.get_result().spelling,
                                    'params': params
                                }

                        elif canonical.kind == clang.cindex.TypeKind.RECORD:
                            struct_decl = canonical.get_declaration()
                            has_fields = any(c.kind == clang.cindex.CursorKind.FIELD_DECL for c in struct_decl.get_children())
                            if not has_fields and name.startswith("FMOD_") and decl_key not in seen_decls:
                                seen_decls.add(decl_key)
                                data['handles'].append(name)
                                data['declarations'].append({
                                    'kind': 'handle',
                                    'name': name,
                                    'data': name,
                                    'comment': node.raw_comment
                                })
                            elif has_fields and name and name not in data['structs'] and decl_key not in seen_decls:
                                seen_decls.add(decl_key)
                                fields = self.parse_struct_fields(struct_decl)
                                data['structs'][name] = fields
                                data['declarations'].append({
                                    'kind': 'struct',
                                    'name': name,
                                    'data': (name, fields),
                                    'comment': node.raw_comment
                                })
                        
                        elif (
                            canonical.kind in (
                                clang.cindex.TypeKind.UINT, clang.cindex.TypeKind.ULONG, clang.cindex.TypeKind.ULONGLONG,
                                clang.cindex.TypeKind.INT, clang.cindex.TypeKind.LONG, clang.cindex.TypeKind.LONGLONG
                            )
                            or underlying.spelling in ("unsigned int", "int", "long", "long long", "unsigned long", "unsigned long long")
                        ) and name != "FMOD_BOOL":
                            if name and decl_key not in seen_decls:
                                seen_decls.add(decl_key)
                                data['typedef_uints'].append(name)
                                data['declarations'].append({
                                    'kind': 'typedef_uint',
                                    'name': name,
                                    'data': (name, underlying.spelling),
                                    'comment': node.raw_comment
                                })
                        
                        else:
                            if name and decl_key not in seen_decls and not name.startswith("FMOD_STUDIO_ID"):
                                seen_decls.add(decl_key)
                                data['typedef_aliases'][name] = underlying.spelling

                    case clang.cindex.CursorKind.FUNCTION_DECL:
                        if name and (name.startswith("FMOD_") or name.startswith("FMOD_Studio_")) and decl_key not in seen_decls:
                            seen_decls.add(decl_key)
                            params = [
                                {'name': c.spelling, 'type': c.type.spelling}
                                for c in node.get_children()
                                if c.kind == clang.cindex.CursorKind.PARM_DECL
                            ]
                            func_data = {
                                'name': name,
                                'return_type': node.result_type.spelling,
                                'params': params
                            }
                            data['functions'].append(func_data)
                            data['declarations'].append({
                                'kind': 'function',
                                'name': name,
                                'data': func_data,
                                'comment': node.raw_comment
                            })

                    case clang.cindex.CursorKind.CLASS_DECL:
                        if name and decl_key not in seen_decls:
                            methods = []
                            bases = []
                            for child in node.get_children():
                                if child.kind == clang.cindex.CursorKind.CXX_METHOD:
                                    m_params = []
                                    for mc in child.get_children():
                                        if mc.kind == clang.cindex.CursorKind.PARM_DECL:
                                            default_val = None
                                            toks = [t.spelling for t in mc.get_tokens()]
                                            if "=" in toks:
                                                eq_idx = toks.index("=")
                                                raw_default = " ".join(toks[eq_idx + 1:]).strip()
                                                if raw_default in ("false", "true"):
                                                    default_val = raw_default
                                                elif "*" in mc.type.spelling and raw_default in ("0", "NULL", "nullptr"):
                                                    default_val = "null"
                                                elif re.match(r'^-?\d+(?:\.\d+)?f?$', raw_default):
                                                    default_val = raw_default
                                            m_params.append({
                                                'name': mc.spelling,
                                                'type': mc.type.spelling,
                                                'default': default_val
                                            })
                                    has_default = True
                                    for p in reversed(m_params):
                                        if p['default'] is None:
                                            has_default = False
                                        elif not has_default:
                                            p['default'] = None
                                    methods.append({
                                        'name': child.spelling,
                                        'return_type': child.result_type.spelling,
                                        'params': m_params,
                                        'is_static': child.is_static_method(),
                                        'comment': child.raw_comment
                                    })
                                elif child.kind == clang.cindex.CursorKind.CXX_BASE_SPECIFIER:
                                    base_spelling = child.type.spelling.removeprefix("class ").strip()
                                    bases.append(base_spelling.split("::")[-1])

                            if methods or bases:
                                seen_decls.add(decl_key)
                                data['classes'][name] = {
                                    'name': name,
                                    'bases': bases,
                                    'methods': methods,
                                    'comment': node.raw_comment
                                }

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
                    if nfp != fp or nk != clang.cindex.CursorKind.MACRO_DEFINITION:
                        break
                    val = data['defines'].get(nn)
                    if val is not None:
                        if n == "FMOD_MODE" or nn.startswith(prefix):
                            matched.append((nn, val))
                if matched:
                    typedef_uint_grouped_defines[n] = matched
        data['typedef_uint_grouped_defines'] = typedef_uint_grouped_defines
        data['functions_by_name'] = {f['name'].lower(): f for f in data['functions']}
        data['classes_by_name'] = {c_name.lower(): c for c_name, c in data['classes'].items()}
        data['define_comments'] = {
            d['name']: d.get('comment')
            for d in data.get('declarations', [])
            if d.get('kind') == 'define' and d.get('comment')
        }
        data['typedef_uint_types'] = {
            d['name']: d['data'][1]
            for d in data.get('declarations', [])
            if d.get('kind') == 'typedef_uint'
        }
        return data

def run_formatter(file_path: Path) -> None:
    """Run dotnet format on the generated file to ensure clean, consistent formatting."""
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
    except Exception:
        pass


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
    if not core_inc_path.exists():
        parser.error(f"Core include directory not found: {core_inc_path}")
    if not studio_inc_path.exists():
        parser.error(f"Studio include directory not found: {studio_inc_path}")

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
    learn_subwords_from_classes(core_data['classes'])
    learn_subwords_from_classes(studio_data['classes'])

    # Derive handle types dynamically
    all_structs = set(core_data['structs'].keys()) | set(studio_data['structs'].keys())
    all_raw_handles = [h for h in (core_data['handles'] + studio_data['handles']) if h not in all_structs]
    dynamic_handles = set()
    for h in all_raw_handles:
        dynamic_handles.add(h)
        dynamic_handles.add(get_type_name(h))
    for c_name in list(core_data['classes'].keys()) + list(studio_data['classes'].keys()):
        dynamic_handles.add(c_name)
        dynamic_handles.add(pascal_case(c_name))
    global FMOD_HANDLE_TYPES
    FMOD_HANDLE_TYPES = dynamic_handles

    # Derive colliding types dynamically
    def _get_cs_types(data: dict) -> set[str]:
        types = set()
        for h in data['handles']:
            if h not in all_structs:
                types.add(get_type_name(h))
        for e in data['enums']:
            types.add(get_type_name(e))
        for s in data['structs']:
            types.add(get_type_name(s))
        for tu in data['typedef_uints']:
            if get_matching_defines(tu, data):
                types.add(get_type_name(tu))
        for cb in data['callbacks']:
            types.add(get_type_name(cb))
        for c in data['classes']:
            types.add(pascal_case(c))
        return types

    global COLLIDING_CORE_STUDIO_TYPES
    COLLIDING_CORE_STUDIO_TYPES = _get_cs_types(core_data) & _get_cs_types(studio_data)

    def save_bindings(filename: str, is_studio: bool, data: dict, **kw) -> None:
        print(f"Generating {filename}...")
        content = generate_bindings(data, is_studio, **kw) + "\n"
        path = output_dir / filename
        tmp_path = path.with_suffix(f"{path.suffix}.tmp")
        tmp_path.write_text(content, encoding='utf-8', newline='\n')
        tmp_path.replace(path)
        print(f"Saved {filename} to '{path}'")
        if not args.no_format:
            run_formatter(path)

    save_bindings("Fmod.cs", False, core_data, error_strings=error_strings)
    save_bindings("Fmod.Studio.cs", True, studio_data, extra_callbacks=core_data['callbacks'])
    
    print("Done.")


if __name__ == '__main__':
    main()
