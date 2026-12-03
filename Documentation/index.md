---
title: Harmony 3 documentation
_harmonyHome: true
_disableToc: false
_disableAffix: true
_disableNextArticle: true
_disableContribution: true
---

<section class="intro-panel" aria-labelledby="harmony-3-preview">
  <div>
    <h1 id="harmony-3-preview">Runtime patching<br><span>for .NET</span></h1>
    <p class="intro-description">Harmony lets you change methods of a .NET application while it runs. Your code runs before, after or inside an existing method, and the patches of many mods work together. No file on disk is changed.</p>
    <div class="intro-actions"><a href="articles/basics.md">Get started <span aria-hidden="true">→</span></a><a href="api/index.md">Explore the API <span aria-hidden="true">→</span></a></div>
  </div>
  <div class="starter-panel">
    <div class="starter-heading">Change a return value</div>
    <pre><code class="lang-csharp">[HarmonyPatch(typeof(Player), "GetSpeed")]
static class SpeedPatch
{
    static void Postfix(ref float __result)
    {
        __result *= 1.5f;
    }
}</code></pre>
    <a href="articles/patching-postfix.md">See how postfixes work <span aria-hidden="true">→</span></a>
  </div>
</section>

<p class="version-notice">You're reading the documentation for <strong>Harmony 3</strong>. For Harmony 2, use the <a href="https://harmony.pardeike.net/v2/">2.x documentation</a>.</p>

<h2 id="documentation">Guides and reference</h2>

<div class="entry-grid">
  <section class="entry-card">
    <span class="icon-tile" aria-hidden="true">↗</span>
    <h3>Your first patch</h3>
    <p>New to Harmony? Start with a complete example that patches a method with a prefix and a postfix.</p>
    <a href="articles/intro.md#hello-world-example">Follow the example <span aria-hidden="true">→</span></a>
  </section>
  <section class="entry-card">
    <span class="icon-tile" aria-hidden="true">⊙</span>
    <h3>Infix patching</h3>
    <p>New in v3: apply a prefix, postfix or finalizer to one call or field access inside a method.</p>
    <a href="articles/patching-infix.md">Explore Infix <span aria-hidden="true">→</span></a>
  </section>
  <section class="entry-card">
    <span class="icon-tile" aria-hidden="true">{ }</span>
    <h3>API reference</h3>
    <p>Look up the types, methods and parameters of Harmony. It is generated from the source code.</p>
    <a href="api/index.md">Browse the API <span aria-hidden="true">→</span></a>
  </section>
</div>

## How a patch fits together

[!include[Patch execution](includes/patch-flow.md)]

<section class="home-section" id="introduction">
  <h2>Made for many mods at once</h2>
  <p>Harmony was designed for the case where many mods change the same method. It combines their patches, and the authors can control the order in which they run. Harmony works in .NET and Mono environments, including many Unity games. Not every runtime can do everything, so have a look at the <a href="articles/intro.md#limits-of-runtime-patching">limits of runtime patching</a>.</p>
  <p><a href="articles/patching.md">Choose a patch type</a> · <a href="articles/priorities.md">Understand patch ordering</a></p>
</section>

<section class="home-section" id="getting-started">
  <h2>Get Harmony into your project</h2>
  <p>If you want a single DLL with all dependencies merged in, use the <a href="https://www.nuget.org/packages/Lib.Harmony">Lib.Harmony</a> NuGet package. This is the preferred way. If you want to supply the dependencies yourself, use <a href="https://www.nuget.org/packages/Lib.Harmony.Thin">Lib.Harmony.Thin</a>.</p>
  <p>This site describes Harmony 3 on the <a href="https://github.com/pardeike/Harmony/tree/v3">v3 branch</a>. Before you use a new API, check which Harmony version your application loads. <a href="articles/basics.md">Install and apply patches</a> explains the steps.</p>
</section>

<section class="home-section" id="community">
  <h2>Made for the modding community</h2>
  <p>Andreas Pardeike created Harmony for the game RimWorld and its large modding community. Today, many games and other applications use it.</p>
  <p>If you are stuck or have a question that this site does not answer, join the official <a href="https://discord.gg/xXgghXR">Discord server</a> or file an issue on <a href="https://github.com/pardeike/Harmony/issues">GitHub</a>. If you find an error in these guides, a pull request is welcome.</p>
  <p id="contact">Contact Andreas at <a href="mailto:andreas@pardeike.net">andreas@pardeike.net</a>. <span id="donations">Support Harmony on <a href="https://www.patreon.com/pardeike">Patreon</a>.</span></p>
</section>
