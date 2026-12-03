<figure class="patch-figure">
  <figcaption>On each call · the ordinary execution path</figcaption>
  <ol class="patch-flow">
    <li><div class="patch-step patch-prefix"><strong>Prefix</strong><small>Read arguments, change them, or skip the original.</small></div></li>
    <li><div class="patch-step"><strong>Original</strong><small>The method body, with the changes of all transpilers and Infixes.</small></div></li>
    <li><div class="patch-step patch-postfix"><strong>Postfix</strong><small>Read or change the result. It also runs after a skip.</small></div></li>
  </ol>
  <div class="patch-recovery"><div class="patch-step patch-finalizer"><strong>Finalizer · success or exception</strong><small>If a method has one, it runs last, when the steps above have finished or when one of them throws.</small></div></div>
  <p class="diagram-note">A prefix can skip the original, and the postfixes still run. An exception stops the sequence, so the remaining postfixes do not run. A finalizer can observe, replace or suppress that exception.</p>
</figure>
