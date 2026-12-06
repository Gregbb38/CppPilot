namespace CppPilot.Cloud;

public static partial class SitePages
{
    public static IResult GetStarted(SiteOptions site) => Page("Get started with CppPilot in Visual Studio",
        "Install CppPilot, connect your own Codex or Claude account or optional CppPilot Cloud, and run your first C++ build analysis in Visual Studio.",
        "/get-started", site, $$"""
        <article class="start-guide">
          <section class="error-hero">
            <p class="error-eyebrow">CppPilot / Getting started</p>
            <h1>Set up CppPilot in Visual Studio</h1>
            <p class="lead">Install the extension, connect one AI provider, and try an analysis on your C++ project.
            Use your own Codex or Claude account. If you have neither, CppPilot Cloud provides optional AI access.</p>
            <p class="error-meta">Free extension <span aria-hidden="true">/</span> One AI connection required</p>
          </section>
          <div class="error-layout">
            <aside class="error-sidebar"><nav class="error-sections" aria-label="On this page">
              <p class="error-eyebrow">Setup steps</p><ol>
                <li><a href="#requirements"><span class="toc-number" aria-hidden="true">01</span><span>Check the requirements</span></a></li>
                <li><a href="#install"><span class="toc-number" aria-hidden="true">02</span><span>Install the extension</span></a></li>
                <li><a href="#choose-ai"><span class="toc-number" aria-hidden="true">03</span><span>Connect Codex, Claude, or Cloud</span></a></li>
                <li><a href="#first-action"><span class="toc-number" aria-hidden="true">04</span><span>Run your first analysis</span></a></li>
                <li><a href="#permissions"><span class="toc-number" aria-hidden="true">05</span><span>Review requested actions</span></a></li>
                <li><a href="#troubleshooting"><span class="toc-number" aria-hidden="true">06</span><span>Resolve setup issues</span></a></li>
              </ol><a class="error-back" href="/features">Explore the features <span aria-hidden="true">&rarr;</span></a>
            </nav></aside>
            <div class="error-main">
              {{IllustrateWorkflow(new Workflow("The first session", "An explanation is read-only. Code changes begin when you request a correction and are handled through the extension's approval controls.",
                [("Install", "Add the Visual Studio extension"), ("Connect", "Choose one AI account"), ("Analyze", "Read the explanation"), ("Review", "Request and check a fix")]))}}

              <section class="topic-section" id="requirements">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">01</span><h2>Check the requirements</h2></div>
                <div class="readiness-grid">
                  <div><h3>Visual Studio + C++</h3><p>Visual Studio 2022 or later with the MSVC C++ x64/x86 build tools.
                  A separate extension package supports Visual Studio 2019.</p></div>
                  <div><h3>One AI connection</h3><p>Your Codex account, your Claude account, or CppPilot Cloud.
                  An internet connection is needed for AI requests.</p></div>
                  <div><h3>Git for reviews</h3><p>Git is needed to review Git changes. It is not a prerequisite for explaining a build diagnostic.</p></div>
                </div>
                <p>If the C++ tools are missing, open <strong>Visual Studio Installer &gt; Modify</strong> and select
                <strong>Desktop development with C++</strong>, with the toolset and Windows SDK your project requires.</p>
              </section>

              <section class="topic-section" id="install">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">02</span><h2>Install the extension</h2></div>
                <ol>
                  <li>In Visual Studio, open <strong>Extensions &gt; Manage Extensions</strong> and search for <strong>CppPilot</strong>.
                  You can also open its <a href="{{Encode(site.MarketplaceUrl)}}">Visual Studio Marketplace page</a>.</li>
                  <li>Install the package for your Visual Studio version. Follow Visual Studio's prompts to close or restart the IDE.</li>
                  <li>Open your C++ solution or workspace, then choose <strong>Extensions &gt; CppPilot &gt; Home</strong>.</li>
                </ol>
                <p><strong>Check:</strong> the CppPilot menu and tool window should now be available. Installation alone does not connect
                an AI account; choose the option below that matches your setup.</p>
              </section>

              <section class="topic-section" id="choose-ai">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">03</span><h2>Connect one AI provider</h2></div>
                <p>You do not need both Codex and Claude. With your own provider account, no CppPilot subscription is required;
                that provider's pricing and usage limits apply. CppPilot Cloud is optional.</p>
                <div class="provider-options">
                  <div class="provider-option"><p class="provider-label">Your existing account</p><h3>Codex</h3>
                  <p>Use the Codex CLI installed on your computer with your own sign-in.</p>
                  <p>Includes access to CppPilot's AI chat and interactive debugger tools.</p><a href="#codex-route">Codex setup &rarr;</a></div>
                  <div class="provider-option"><p class="provider-label">Your existing account</p><h3>Claude</h3>
                  <p>Use the Claude Code CLI installed on your computer with your own sign-in.</p>
                  <p>Includes access to CppPilot's AI chat and interactive debugger tools.</p><a href="#claude-route">Claude setup &rarr;</a></div>
                  <div class="provider-option"><p class="provider-label">Neither account?</p><h3>CppPilot Cloud</h3>
                  <p>Sign in with an email address. We provide AI access through the service, without a separate Codex or Claude account.</p>
                  <p>Free and Pro plans have usage allowances. AI chat and interactive debugging are included.</p><a href="#cloud-route">Cloud setup &rarr;</a></div>
                </div>

                <section class="provider-route" id="codex-route">
                  <h3>With your own Codex account</h3>
                  <ol>
                    <li>If needed, install the Windows Codex CLI using the <a href="https://developers.openai.com/codex/cli/">official OpenAI instructions</a>.
                    CppPilot needs the command-line tool, even if you already use Codex in another application.</li>
                    <li>Open <strong>Extensions &gt; CppPilot &gt; AI CLI Settings...</strong>, select <strong>Codex</strong>, and check the detected executable.
                    Use <strong>Change</strong> to select your existing <code>codex.exe</code> if it was not found.</li>
                    <li>If Codex is not signed in, choose <strong>Sign In</strong>. CppPilot starts the official <code>codex login</code> browser flow.
                    Complete it with your own account.</li>
                  </ol>
                  <p class="route-check"><strong>Check:</strong> settings should show the detected CLI path and version.
                  If a fix reports a missing sandbox helper, use a complete Windows Codex bundle rather than a standalone executable.</p>
                  <p>If CppPilot finds neither Codex nor Claude, its Home page offers <strong>Select an installed CLI...</strong>:
                  choose your <code>codex.exe</code> or <code>claude.exe</code>, and CppPilot checks it and uses it.</p>
                </section>

                <section class="provider-route" id="claude-route">
                  <h3>With your own Claude account</h3>
                  <ol>
                    <li>If needed, install Claude Code for Windows using the <a href="https://code.claude.com/docs/en/getting-started#install-claude-code">official Anthropic instructions</a>.</li>
                    <li>Run <code>claude</code> once in a terminal and complete its sign-in flow with your own account.</li>
                    <li>Open <strong>Extensions &gt; CppPilot &gt; AI CLI Settings...</strong> and select <strong>Claude</strong>.
                    If it was not detected, use <strong>Change</strong> to select <code>claude.exe</code> or <code>claude.cmd</code>.</li>
                  </ol>
                  <p class="route-check"><strong>Check:</strong> settings should show the CLI path, version, and compatibility information.
                  Claude checks authentication when a request starts; the presence of an executable alone does not prove it is signed in.</p>
                  <p>If Claude is selected but Claude CLI is missing, CppPilot offers the same choices as for Codex:
                  <a href="#cloud-route">CppPilot Cloud</a>, the installation guide, or your existing <code>claude.exe</code>.</p>
                </section>

                <section class="provider-route" id="cloud-route">
                  <h3>With CppPilot Cloud</h3>
                  <ol>
                    <li>Open <strong>AI CLI Settings &gt; CppPilot Cloud</strong>. When no AI CLI is installed, CppPilot Home also offers
                    <strong>Use CppPilot Cloud</strong>.</li>
                    <li>Start the sign-in and enter your email address in the browser. Open the emailed link, check that its code matches
                    the one shown in Visual Studio, and confirm.</li>
                    <li>Return to Visual Studio. CppPilot downloads and verifies the official Codex CLI when needed and sends its requests through Cloud.</li>
                  </ol>
                  <p class="route-check"><strong>Check:</strong> the Cloud page shows your plan and usage. See <a href="/pricing">the allowances and limits</a>.
                  To use your own Codex or Claude account later, turn Cloud off in settings and select that provider.</p>
                </section>
              </section>

              <section class="topic-section" id="first-action">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">04</span><h2>Run your first analysis</h2></div>
                <p>Start with a build diagnostic in a C++ project. If you want to try a simple case, use a small console project with the
                example below. Otherwise, use an existing error from your build.</p>
                {{IllustratedCodePair("Example diagnostic: C2065", "int main() {\n    int count = 3;\n    return Count;\n}", "Expected correction", "int main() {\n    int count = 3;\n    return count;\n}", "C++ identifiers are case-sensitive. This example gives the workflow a small, visible correction to check.")}}
                <ol>
                  <li>Build the project in Visual Studio. Choose <strong>Extensions &gt; CppPilot &gt; Check Last Build Errors</strong>, or
                  right-click the diagnostic in the Error List and choose <strong>Fix with CppPilot</strong>.</li>
                  <li>Read the explanation. Use <strong>Open location</strong> to inspect the relevant source line.</li>
                  <li>Choose <strong>Fix</strong> for one diagnostic. Review any requested edits or commands in the approval notification.</li>
                  <li>CppPilot rebuilds the relevant C++ project when Visual Studio can identify its build scope. Check whether the diagnostic
                  is resolved or still present; build manually if no automatic verification was possible.</li>
                </ol>
                <figure class="product-screenshot">{{Screenshot("build-errors", "CppPilot build diagnostics in Visual Studio, with an explanation, Fix, and Open location actions", false)}}
                <figcaption>The diagnostic workflow in Visual Studio. Your error messages depend on the active project and build configuration.</figcaption></figure>
                <p>If the build already succeeds, use <strong>Review with CppPilot</strong> from Git Changes, or right-click your solution and
                choose <strong>CppPilot &gt; Analyze Solution</strong> for a read-only starting point.</p>
              </section>

              <section class="topic-section" id="permissions">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">05</span><h2>Review requested actions</h2></div>
                <p>Explanations, reviews, and analyses start read-only. When you request a fix, the AI can ask to change files or run commands.
                CppPilot shows the request inside Visual Studio with its reason, affected paths, and working directory.</p>
                {{IllustrateWorkflow(new Workflow("A requested change", "Review the request in the context of your current task. You can cancel an operation and manage remembered permissions in AI CLI Settings.",
                  [("Request", "The AI explains the action"), ("Decide", "Allow once, set a scope, or deny"), ("Check", "Inspect changes and build results")]))}}
                <p>With your own Codex or Claude account, the selected CLI sends the code and context needed for the action to that provider.
                With Cloud, requests are relayed through CppPilot Cloud to OpenAI. See <a href="/privacy">how code and account data are handled</a>.</p>
              </section>

              <section class="topic-section" id="troubleshooting">
                <div class="cause-heading"><span class="cause-number" aria-hidden="true">06</span><h2>If setup does not work</h2></div>
                <div class="troubleshooting">
                  <details><summary>The CppPilot menu is missing</summary><p>Check that the extension is installed and enabled in
                  <strong>Extensions &gt; Manage Extensions</strong>, that the package matches your Visual Studio version, and that any pending
                  installation finished after closing Visual Studio. Restart the IDE after the installation completes.</p></details>
                  <details><summary>Codex or Claude is not detected</summary><p>Open <strong>AI CLI Settings</strong> and check the selected provider.
                  Use <strong>Change</strong> to select its executable directly. In a new terminal, <code>codex --version</code> or
                  <code>claude --version</code> helps establish whether the tool is on PATH. A provider account alone does not install its CLI.</p></details>
                  <details><summary>The provider asks me to sign in</summary><p>For Codex, use <strong>Sign In</strong> in settings or
                  <code>codex login</code>. For Claude, run <code>claude</code> in a terminal and complete authentication there.
                  Retry the action after signing in with the same installation that CppPilot uses.</p></details>
                  <details><summary>Cloud sign-in has not finished</summary><p>Open the emailed link, compare its code with Visual Studio,
                  and confirm the sign-in. The link expires after 15 minutes. If it expired, start a new sign-in from the extension.
                  Check your spam folder if the message did not arrive.</p></details>
                  <details><summary>A fix reports a missing Codex sandbox helper</summary><p>Keep the complete Windows Codex bundle together,
                  including <code>codex-command-runner.exe</code> and <code>codex-windows-sandbox-setup.exe</code> beside <code>codex.exe</code>.
                  Select that installation in settings. Copying only codex.exe can be insufficient for fix and review actions.</p></details>
                  <details><summary>A usage limit was reached</summary><p>With your own account, your provider's limits apply. With Cloud, open
                  the Cloud page to check the weekly and monthly usage shown for your plan. The <a href="/pricing">plans page</a> explains
                  how these limits reset. You can switch to your own provider account by turning Cloud off.</p></details>
                  <details><summary>There is no solution open, or this is a CMake folder</summary><p>Open your C++ workspace and build it first.
                  In a folder-based CMake workspace, use <strong>Build &gt; Build All</strong>, then check the last build errors.
                  Commands that analyze solution and project files need a supported solution or project context.</p></details>
                </div>
              </section>

              <section class="error-related"><p class="error-eyebrow">Next steps</p><h2>Choose a task in your workspace</h2>
                <div class="next-actions">
                  <a href="/features/code-review">Review Git changes<span>Start from the Git Changes window.</span></a>
                  <a href="/features/project-analysis">Check project settings<span>Compare effective build configurations.</span></a>
                  <a href="/guides/analyze-crash-dump">Analyze a crash dump<span>Use a .dmp file with matching symbols.</span></a>
                  <a href="/features/debugging">Inspect a paused program<span>Use your own Codex or Claude account.</span></a>
                </div>
              </section>
            </div>
          </div>
        </article>
        """);
}
