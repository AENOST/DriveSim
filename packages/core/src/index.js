'use strict';
module.exports = Object.assign({},
  require('./rng.js'), require('./blueprint.js'), require('./exam.js'), require('./scoring.js'),
  { rating: require('./rating.js'), srs: require('./srs.js'), practice: require('./practice.js'), learner: require('./learner.js'), readiness: require('./readiness.js').readiness,
    progress: require('./progress.js'), profile: require('./profile.js'), roadmap: require('./roadmap.js'),
    situations: require('./situations.js'), xp: require('./xp.js'), scenarios: require('./scenarios.js') });
