using System.Text;

namespace CodeForge.Core;

/// <summary>
/// Debugging Perl. Kryndev's debugger for Perl is a Perl module that <c>perl -d</c> loads (it uses only modules that come
/// with Perl, so there's nothing to install) and that speaks the Debug Adapter Protocol on a local port, as Delve does for
/// Go. The same module as the Mac version's. Breakpoints, Step Over/Into/Out, Pause, Locals and evaluating expressions,
/// with Strawberry Perl or the perl that comes with Git for Windows.
/// </summary>
public static class PerlDebugger
{
    public const string ModuleName = "KryndevDB.pm";

    /// <summary>Writes the module into <paramref name="folder"/> when it's missing or out of date, and returns where it is.</summary>
    public static string Install(string folder)
    {
        Directory.CreateDirectory(folder);
        var module = Path.Combine(folder, ModuleName);
        // Unix line endings whatever the checkout has: Git's perl reads a carriage return as part of the line.
        var text = Source.ReplaceLineEndings("\n") + "\n";
        if (!File.Exists(module) || File.ReadAllText(module) != text) File.WriteAllText(module, text, new UTF8Encoding(false));
        return module;
    }

    /// <summary>
    /// The environment that makes <c>perl -d program.pl</c> load the module instead of perl's own command-line debugger.
    /// Git's perl (Cygwin) doesn't take C:\… as a full path for require, so it's turned into /c/… there.
    /// </summary>
    public static Dictionary<string, string> Environment(string module)
    {
        var path = module.Replace("\\", "\\\\").Replace("'", "\\'");
        return new()
        {
            ["PERL5DB"] = $"BEGIN {{ my $m = '{path}'; $m = Cygwin::win_to_posix_path($m) if defined &Cygwin::win_to_posix_path; require $m }}",
        };
    }

    /// <summary>The module. It prints "Perl debugger listening at: 127.0.0.1:&lt;port&gt;" and waits for Kryndev to connect.</summary>
    public const string Source = """"
# Kryndev's Perl debugger: speaks the Debug Adapter Protocol over a local socket, like Delve.
# Loaded with `PERL5DB='BEGIN { require "KryndevDB.pm" }' perl -d program.pl`. Uses only modules that come with Perl.
package DB;

use strict;
use warnings;
no warnings 'once';
use IO::Socket::INET ();
use IO::Select ();
use JSON::PP ();
use Cwd ();

our ($single, $trace, $signal) = (1, 0, 0);   # perl calls DB::DB on every statement while $single is set

my $json = JSON::PP->new->utf8->canonical->allow_nonref;
my ($client, $buffer, $seq) = (undef, '', 1);
my $started = 0;            # the client has connected and said configurationDone
our $ready;                 # set once this file has finished loading: perl calls DB::DB while it loads its modules
our $inside = 0;            # running debugger code: statements of other packages it uses aren't the program's
my %breakpoints;            # absolute path => { line => 1 }
my %absolute;               # file name as perl knows it => absolute path
my %key;                    # file name as perl knows it => how breakpoints are looked up
my ($mode, $mode_depth) = ('continue', 0);   # continue | in | over | out
my $statements = 0;
my (@frames, %references, $next_reference);
my $exited = 0;
my $cygwin = defined &Cygwin::win_to_posix_path;   # Git for Windows' perl: /c/Users/… paths

sub absolute {
    my ($file) = @_;
    return $absolute{$file} //= do {
        my $path = $file;
        utf8::encode($path) if utf8::is_utf8($path);   # file names are bytes; the protocol's JSON gives characters
        $path = Cygwin::win_to_posix_path($path) if $cygwin && $path =~ /^[A-Za-z]:[\\\/]/;
        $path =~ /^\(eval|^-e$/ ? $path : (Cwd::abs_path($path) // $path);
    };
}

# The same file whichever way it's written: on Windows Kryndev sends C:\…, perl says C:/… (or /c/… under Git's perl),
# in any case.
sub key {
    my ($file) = @_;
    return $key{$file} //= do {
        my $path = absolute($file);
        if ($^O eq 'MSWin32' || $cygwin) { $path = Cygwin::posix_to_win_path($path) if $cygwin && $path =~ m{^/}; $path =~ tr{\\}{/}; $path = lc $path }
        $path;
    };
}

# A path as Kryndev reads it: C:\… on Windows, and characters for the JSON.
sub client_path {
    my $path = absolute($_[0]);
    if ($cygwin && $path =~ m{^/}) { $path = Cygwin::posix_to_win_path($path) }
    $path =~ tr{/}{\\} if $^O eq 'MSWin32' || $cygwin;
    utf8::decode($path);
    return $path;
}

my $home = key(Cwd::getcwd());   # the program's folder: stepping stays in its files (Just My Code)

# ---- Protocol ----

sub send_message {
    my ($message) = @_;
    return unless $client;
    $message->{seq} = $seq++;
    my $body = $json->encode($message);
    local $SIG{PIPE} = 'IGNORE';
    print {$client} 'Content-Length: ' . length($body) . "\r\n\r\n" . $body or undef $client;
}

sub event { send_message({ type => 'event', event => $_[0], body => $_[1] // {} }) }

sub respond {
    my ($request, $body, $error) = @_;
    send_message({ type => 'response', request_seq => $request->{seq}, command => $request->{command},
                   success => $error ? JSON::PP::false : JSON::PP::true,
                   ($error ? (message => $error) : ()), body => $body // {} });
}

# One message, waiting for it unless `$wait` is 0 (then undef when nothing has arrived).
sub read_message {
    my ($wait) = @_;
    while ($client) {
        if ($buffer =~ /^Content-Length: (\d+)\r\n\r\n/s && length($buffer) >= length($&) + $1) {
            my $header = length($&);
            my $body = substr($buffer, $header, $1);
            substr($buffer, 0, $header + $1) = '';
            return eval { $json->decode($body) };
        }
        return undef if defined $wait && !IO::Select->new($client)->can_read($wait);
        my $read = sysread($client, my $chunk, 65536);
        if (!$read) { undef $client; return undef }
        $buffer .= $chunk;
    }
    return undef;
}

# ---- Connecting ----

sub connect_client {
    my $server = IO::Socket::INET->new(LocalAddr => '127.0.0.1', LocalPort => 0, Listen => 1, ReuseAddr => 1)
        or die "Kryndev's Perl debugger couldn't open a local port: $!\n";
    print STDOUT 'Perl debugger listening at: 127.0.0.1:' . $server->sockport . "\n";
    STDOUT->flush;
    $client = $server->accept;
    close $server;
    return unless $client;
    binmode $client;
    $client->autoflush(1);
    # Output appears as it's printed (a pipe would hold it back until the program ends), so a stop shows what came before.
    { my $previous = select(STDERR); $| = 1; select(STDOUT); $| = 1; select($previous) }
    # Until configurationDone: initialize, launch and the breakpoints.
    while (my $request = read_message()) {
        last if handle($request);
    }
}

# ---- Stopping ----

# The stack where the program stopped. Inside DB::DB, caller(1) is the program's statement.
sub collect_frames {
    @frames = ();
    for (my $level = 1; ; $level++) {
        my @here = caller($level);
        last unless @here;
        my @call = caller($level + 1);   # from package DB, this also sets @DB::args to the sub's arguments
        my $name = $call[3] // 'main';
        $name = 'main' if $name eq 'main::BEGIN';
        push @frames, { name => $name, file => $here[1], line => $here[2], level => $level,
                        arguments => ($call[4] ? [@DB::args] : undef) };
    }
}

# Reads requests until one resumes the program (continue, a step, disconnect).
sub stopped {
    my ($reason) = @_;
    %references = ();
    $next_reference = 1000;
    event('stopped', { reason => $reason, threadId => 1, allThreadsStopped => JSON::PP::true });
    while (my $request = read_message()) {
        return if handle($request);
    }
    $mode = 'continue';   # the client went away: let the program finish
    $single = 0;
}

# Variables declared with my/our/state in the current sub up to the current line, from the source.
sub lexical_names {
    my ($frame) = @_;
    no strict 'refs';
    my $source = \@{"main::_<$frame->{file}"};
    return () unless @$source;
    my $first = 1;
    for (my $line = $frame->{line}; $line >= 1; $line--) {
        my $text = $source->[$line] // '';
        if ($frame->{name} ne 'main' && $text =~ /^\s*sub\s+\w/) { $first = $line; last }
    }
    my (@names, %seen);
    for my $line ($first .. $frame->{line} - 1) {
        my $text = $source->[$line] // '';
        $text =~ s/(?<![\$\\])#.*$//;
        while ($text =~ /\b(?:my|our|state)\s*(\([^)]*\)|[\$\@%]\w+)/g) {
            for my $name ($1 =~ /([\$\@%]\w+)/g) { push @names, $name unless $seen{$name}++ }
        }
    }
    return @names;
}

# Evaluates in the program's own scope: code compiled in package DB sees the lexicals of the first frame outside it.
sub evaluate_here {
    my ($code) = @_;
    local $@;
    my @result = eval "no strict; no warnings; package main; $code";
    return ($@ ? undef : 1, $@, @result);
}

sub reference_for {
    my ($value) = @_;
    my $type = ref $value;
    return 0 unless $type eq 'ARRAY' || $type eq 'HASH' || (Scalar::Util::blessed($value) && Scalar::Util::reftype($value) =~ /^(?:ARRAY|HASH)$/);
    my $id = $next_reference++;
    $references{$id} = $value;
    return $id;
}

sub describe {
    my ($value) = @_;
    return 'undef' unless defined $value;
    my $type = ref $value;
    if (!$type) { return $value =~ /^-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?$/ ? $value : $json->encode("$value") }
    my $class = Scalar::Util::blessed($value);
    my $kind = Scalar::Util::reftype($value);
    my $prefix = $class ? "$class=" : '';
    return $prefix . 'ARRAY(' . scalar(@$value) . ' items)' if $kind eq 'ARRAY';
    return $prefix . 'HASH(' . scalar(keys %$value) . ' keys)' if $kind eq 'HASH';
    return $prefix . $kind;
}

sub variable {
    my ($name, $value) = @_;
    # '' . : a number would go out as a JSON number, and the protocol (and Kryndev) wants text.
    return { name => $name, value => '' . describe($value), type => (ref($value) || 'scalar'), variablesReference => reference_for($value) };
}

sub locals {
    my $frame = $frames[0] or return [];
    my @variables;
    for my $name (lexical_names($frame)) {
        # strict vars: a name declared in a block that has ended isn't in scope (it would be read as a global).
        my ($ok, undef, @value) = evaluate_here("use strict 'vars'; \\$name");
        next unless $ok && @value && ref $value[0];
        my $value = $name =~ /^\$/ ? ${ $value[0] } : $value[0];
        push @variables, variable($name, $value);
    }
    push @variables, variable('@_', $frame->{arguments}) if $frame->{arguments} && @{ $frame->{arguments} };
    return \@variables;
}

sub children {
    my ($value) = @_;
    return [] unless defined $value;
    my $kind = Scalar::Util::reftype($value) // '';
    return [ map { variable("[$_]", $value->[$_]) } 0 .. $#$value ] if $kind eq 'ARRAY';
    return [ map { variable("{$_}", $value->{$_}) } sort keys %$value ] if $kind eq 'HASH';
    return [];
}

# ---- Requests ----

# Returns true when the request resumes the program.
sub handle {
    my ($request) = @_;
    my $command = $request->{command} // '';
    my $arguments = $request->{arguments} // {};
    if ($command eq 'initialize') {
        respond($request, { supportsConfigurationDoneRequest => JSON::PP::true, supportsEvaluateForHovers => JSON::PP::true });
        event('initialized');
    } elsif ($command eq 'launch' || $command eq 'attach') {
        respond($request);
    } elsif ($command eq 'setBreakpoints') {
        my $path = key($arguments->{source}{path} // '');
        my @lines = map { $_->{line} } @{ $arguments->{breakpoints} // [] };
        $breakpoints{$path} = { map { $_ => 1 } @lines };
        respond($request, { breakpoints => [ map { { verified => JSON::PP::true, line => $_ } } @lines ] });
    } elsif ($command eq 'setExceptionBreakpoints' || $command eq 'setFunctionBreakpoints') {
        respond($request, { breakpoints => [] });
    } elsif ($command eq 'configurationDone') {
        respond($request);
        $started = 1;
        return 1;
    } elsif ($command eq 'threads') {
        respond($request, { threads => [ { id => 1, name => 'main' } ] });
    } elsif ($command eq 'stackTrace') {
        my $id = 0;
        respond($request, { stackFrames => [ map { { id => $id++, name => $_->{name}, line => $_->{line}, column => 1,
                                                     source => { path => client_path($_->{file}), name => (split m{[/\\]}, client_path($_->{file}))[-1] } } } @frames ],
                            totalFrames => scalar @frames });
    } elsif ($command eq 'scopes') {
        my $frame = $arguments->{frameId} // 0;
        # Only the frame where the program stopped: its lexicals are the ones an eval here can see.
        respond($request, { scopes => [ { name => 'Locals', variablesReference => $frame == 0 ? 1 : 0, expensive => JSON::PP::false } ] });
    } elsif ($command eq 'variables') {
        my $reference = $arguments->{variablesReference} // 0;
        respond($request, { variables => $reference == 1 ? locals() : children($references{$reference}) });
    } elsif ($command eq 'evaluate') {
        my $expression = $arguments->{expression} // '';
        my ($ok, $error, @result) = evaluate_here($expression);
        if ($ok) {
            my $value = @result > 1 ? [@result] : $result[0];
            respond($request, { result => '' . describe($value), variablesReference => reference_for($value) });
        } else {
            $error =~ s/ at \(eval \d+\) line \d+.*//s;
            respond($request, {}, $error);
        }
    } elsif ($command eq 'continue') {
        respond($request, { allThreadsContinued => JSON::PP::true });
        ($mode, $mode_depth) = ('continue', 0);
        return 1;
    } elsif ($command eq 'next' || $command eq 'stepIn' || $command eq 'stepOut') {
        respond($request);
        ($mode, $mode_depth) = ({ next => 'over', stepIn => 'in', stepOut => 'out' }->{$command}, scalar @frames);
        return 1;
    } elsif ($command eq 'pause') {
        respond($request);
        ($mode, $mode_depth) = ('in', 0);
        return 1;
    } elsif ($command eq 'disconnect' || $command eq 'terminate') {
        respond($request);
        close $client if $client;
        undef $client;
        $single = 0;
        CORE::exit(0) if $arguments->{terminateDebuggee} // 1;
        return 1;
    } else {
        respond($request, {}, "Kryndev's Perl debugger doesn't support $command");
    }
    return 0;
}

# ---- The hook perl calls before each statement ----

sub DB {
    return if !$ready || $inside || $exited;
    local $inside = 1;
    local ($single, $trace) = (0, 0);   # the debugger's own work isn't stepped through
    my (undef, $file, $line) = caller(0);
    if (!$started) {
        connect_client();
        $started = 1;
        unless ($client) { $exited = 1; return }
    }
    my $at_breakpoint = %breakpoints && $breakpoints{ key($file) } && $breakpoints{ key($file) }{$line};
    if (!$at_breakpoint && $mode eq 'continue') {
        # Now and then, see whether Pause was pressed.
        if (++$statements % 200 == 0 && $client && IO::Select->new($client)->can_read(0)) {
            my $request = read_message(0);
            if ($request && ($request->{command} // '') eq 'pause') { respond($request); collect_frames(); stopped('pause') }
            elsif ($request) { handle($request) }
        }
        return;
    }
    # Steps don't stop in Perl's own modules (strict.pm, Carp…), only in the program's files.
    return if !$at_breakpoint && index(key($file), "$home/") != 0;
    collect_frames();
    my $depth = @frames;
    my $stop = $at_breakpoint ? 'breakpoint'
             : $mode eq 'in' ? 'step'
             : $mode eq 'over' && $depth <= $mode_depth ? 'step'
             : $mode eq 'out' && $depth < $mode_depth ? 'step'
             : undef;
    return unless $stop;
    stopped($stop);
}

END {
    $exited = 1;
    if ($client) {
        event('exited', { exitCode => $? >> 0 });
        event('terminated');
        close $client;
    }
}

require Scalar::Util;
$ready = 1;
"""";
}
