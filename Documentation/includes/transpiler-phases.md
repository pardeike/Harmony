<figure class="patch-figure">
  <figcaption>Two different moments · building a patch and running it</figcaption>
  <div class="patch-phase">
    <strong>1. When Harmony builds or rebuilds the replacement</strong>
    <ol class="patch-flow">
      <li><div class="patch-step"><strong>Original IL</strong><small>The instructions of the method</small></div></li>
      <li><div class="patch-step patch-build"><strong>Transpiler</strong><small>Changes the instructions</small></div></li>
      <li><div class="patch-step"><strong>Replacement</strong><small>The changed instructions plus the calls to the prefixes, postfixes and finalizers</small></div></li>
    </ol>
  </div>
  <div class="patch-phase">
    <strong>2. Each time the patched method is called</strong>
    <ol class="patch-flow">
      <li><div class="patch-step patch-prefix"><strong>Prefix</strong><small>Before the body</small></div></li>
      <li><div class="patch-step"><strong>Edited body</strong><small>Runs the instructions from step 1</small></div></li>
      <li><div class="patch-step patch-postfix"><strong>Postfix</strong><small>After the body, also after a skip</small></div></li>
    </ol>
  </div>
  <p class="diagram-note">The transpiler itself runs while Harmony builds the method. The code that it inserts runs later, when a call reaches it. The second row shows the ordinary path. A method can also have finalizers that handle success and exceptions.</p>
</figure>
