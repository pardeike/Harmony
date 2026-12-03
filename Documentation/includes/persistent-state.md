<figure class="patch-figure">
  <figcaption>Persistent state · one async call or enumeration</figcaption>
  <div class="patch-scope">
    <span class="scope-label">One async call or one enumeration</span>
    <ol class="patch-flow">
      <li><div class="patch-step"><strong>Run</strong><small>A patch reads or changes its named value.</small></div></li>
      <li><div class="patch-step"><strong>Suspend</strong><small>The method stops at a yield, or at an await that has to wait.</small></div></li>
      <li><div class="patch-step"><strong>Resume</strong><small>A later patch in the same patch class sees the saved value.</small></div></li>
    </ol>
    <div class="state-track"><code>ArgumentMode.Persistent</code> · the same named value across suspensions</div>
  </div>
  <p class="diagram-note">Each call and each enumerator gets its own value, and it starts at <code>default</code>. The ordinary outer <code>__state</code> and named locals start again with each call of <code>MoveNext</code>. The persistent-state limits describe the supported compiler protocols and the cleanup.</p>
</figure>
