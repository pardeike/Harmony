# Writing Harmony documentation

This guide is mandatory for the articles in `Documentation/articles`, the landing pages, the shared figures in `Documentation/includes` and the XML documentation comments in `Harmony/`.

Harmony documentation teaches developers how to use Harmony. It is not a condensed form of the implementation, the test suite or a specification. Optimize for comprehension, not for the lowest word count.

Users rejected the first Harmony 3 documentation as hard to follow (issue #797). They asked for the style of the Harmony 2 documentation, which Andreas wrote by hand. That documentation is the reference.

## Before you write

1. Read the Harmony 2 version of the page you change: `git show v2.4.3:Documentation/articles/<name>.md`. The published copy is at https://harmony.pardeike.net/v2/.
2. If the page has no Harmony 2 version, read two related Harmony 2 pages. Good models are `patching-prefix.md` (a patch type), `patching-auxiliary.md` (a set of rules) and `patching-transpiler.md` (a tutorial).
3. For XML comments, read the Harmony 2 comments of a similar member, for example `git show v2.4.3:Harmony/Public/Harmony.cs`.
4. Study how that text formulates and how it builds understanding. Then write the Harmony 3 text in the same way. Do not copy Harmony 2 passages, and do not go back to the Harmony 2 layout. The Harmony 3 site design and page set stay.

Do this for each task. Do not write from your memory of the style.

## The reader

The reader is a modder who knows C# and wants to change a game. The reader does not know Harmony's internal concepts or its implementation. Many readers are new to reflection and IL. English is often their second language. They read a page from top to bottom to learn a concept.

## How a page teaches

Present information in this order, where it applies:

1. What the feature does.
2. Why you would use it. A short "It is commonly used to:" list works well.
3. How to use it in a common scenario.
4. How and why it works.
5. Variations and advanced usage.
6. Limits, exceptions and edge cases.

Then follow these rules:

- Introduce one concept at a time. Give each paragraph one purpose.
- Establish the context before you explain behaviour. Start from the reader's situation: "If you want to share state between your prefix and the corresponding postfix, you can use `__state`."
- Give the reason for each rule. "Patch methods need to be static because Harmony only stores a method pointer" teaches. "Patch methods must be static" does not.
- Offer a mental model when one helps: "Think of it as a local variable."
- Give advice. Say which choice works better together with other mods.
- Put a warning in a `![note]` paragraph.
- The reader must not need the exceptional case to learn the normal case. A reader who stops before the limits must still be able to use the feature.

## Technical completeness

Technical accuracy is mandatory. But not every technical detail belongs in the main explanation.

- Advanced contracts, compatibility rules, implementation details, unusual interactions and exhaustive restrictions are fine print. Put fine print in a section at the end of the page, or on a reference page such as the edge cases page. Link to it from the main explanation.
- If the easier style makes a page too long, split the page. Keep the old anchors on the old page, each with a short pointer to the new page.
- A guide teaches one feature from start to end. Keep its text below about 2,000 words, not counting code.
- A reference page, such as the limits, the edge cases or a list of rules, can be longer, because the reader jumps to one section. On a reference page, each section must stand on its own.
- Do not remove useful technical information to make a page shorter.
- Keep each condition, exception and hedge exact. "Might get inlined" must not become "is inlined".

## Voice

- Write to "you" in natural, complete sentences. Harmony, the runtime and the compiler are the actors: "Harmony searches for a method called ...".
- Use the words of the Harmony 2 documentation: original, patch, patch class, prefix, postfix, transpiler, finalizer, injection, replacement method.
- Do not use internal words such as registration, callback, binding, emitter, pin or envelope when a Harmony 2 word fits. If a new term is necessary, introduce and explain it before you rely on it. Then keep it.
- A heading names the thing or the reader's goal in plain words, in sentence case. Do not write slogans.
- A sentence of personality is welcome. Marketing language is not.
- Do not compress. A fragment such as "Use `ref` to write; type must match." saves words and loses the reader.

The same fact in both styles:

> **Do not write:** Unpatching removes selected registrations and rebuilds the method from its original IL and remaining patches. Removing every patch leaves a Harmony replacement with the original behavior.

> **Write:** Once Harmony has patched a method, it rebuilds that method every time its patches change. In that sense, you cannot truly _unpatch_ a method. You can only patch it with fewer patches.

## Sentence rules

These rules come from Simplified Technical English. Apply them, but never at the cost of the voice above or of a fact.

- Write one idea per sentence. Prefer several simple sentences to one dense sentence. Aim for at most 25 words.
- Put the condition before the instruction: "If the original is static, ...".
- Use active voice and simple tenses.
- Use one term for one thing on a page. Do not rotate synonyms.
- Do not join sentences with semicolons or dashes.

## Examples

- Introduce unfamiliar behaviour with a concrete C# example from a game-like scenario.
- Where it applies, show the original code, the patch and the result that the reader can observe. Explain why the example behaves that way.
- Prefer several small examples to one example that shows many features at once. Use two contrasting examples to show a subtle difference.
- An example must match what Harmony really does. Code that a reader copies lives in `Documentation/examples/*.cs` and is included with `[!code-csharp[...]]`. The examples compile with the solution.
- A short fragment that only shows a signature or an attribute may stay inline.

## When the implementation changes

- Find out which behaviour changed for the reader. Update the examples and explanations that describe it.
- Do not append each implementation detail or test case to the main explanation. A change in the implementation does not always need new text in an article.
- If new text breaks the flow of a section, rewrite the paragraphs around it.
- Keep internal design decisions out of the articles, unless they help the reader understand or use Harmony.

## XML documentation comments

- `<summary>` is one short plain sentence without a final period. For a method, start with a verb: "Creates a new Harmony instance". For a type, field or property, write a noun phrase: "The unique identifier".
- `<param>` and `<returns>` are short noun phrases: "The original method/constructor".
- Use `<remarks>` for the one thing that surprises a user. Write it as you would say it to a colleague. Do not list every edge condition. Those belong in an article.
- Keep the empty `///` line after each comment block.

## Check

Run `./scripts/docs.sh`. It compiles the examples for the oldest and the newest target framework, builds the site into `artifacts/docs/site/docs`, checks links and anchors, and prints `ok`. If you rename a heading, keep its old anchor with an empty `<div id="old-anchor"></div>`. `./scripts/docs.sh --before DIR` compares with an earlier build and reports lost pages, anchors and code examples.

Then read the page once as a modder who has never seen the feature, and verify:

- A developer who does not know the feature can follow the explanation.
- The common case comes before the exceptional cases.
- Each unfamiliar concept has a concrete example, with its observable result where that helps.
- Technical qualifications do not interrupt the main explanation.
- The reader does not have to reconstruct Harmony's implementation in their head.
- The text is still technically accurate.

If an explanation is correct but hard to understand, the page is not finished.

The site design and the shared figures are described in `templates/harmony/README.md`.
